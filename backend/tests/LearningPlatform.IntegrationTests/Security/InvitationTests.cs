using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the invitation tests (emails captured).</summary>
public sealed class InvitationApiFactory : PasswordResetApiFactory;

/// <summary>
/// S1.4e: <c>POST /api/v1/users/invitations</c>, <c>/users/{id}/invitations/resend</c> and
/// <c>/auth/accept-invitation</c> end to end against a disposable database: authorization and the role rules,
/// duplicates, the invitation lifecycle (supersede, expiry, single use), password policy with rollback, email
/// after the commit and delivery failures, concurrency, CSRF/Origin, audit and token secrecy.
/// </summary>
public sealed partial class InvitationTests(InvitationApiFactory factory) : IClassFixture<InvitationApiFactory>, IDisposable
{
    private const string CreatePath = "/api/v1/users/invitations";
    private const string AcceptPath = "/api/v1/auth/accept-invitation";
    private const string FirstPassword = "a-first-password-for-the-invitee";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose()
    {
        factory.Clock.Reset();
        factory.Emails.Failure = null;
        factory.Emails.OnSend = null;
    }

    // ---- Create ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_BySuperAdmin_CreatesAPendingAcademicAdmin_IssuesA7DayToken_AndEmailsTheLink()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();

        using var response = await CreateAsync(admin, email, "Teacher One", "bn");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        var body = JsonSerializer.Deserialize<InvitationResponse>(json, JsonOptions)!;
        Assert.Equal((email, "Teacher One", "AcademicAdmin", "bn", start.AddDays(7), true), (body.Email, body.FullName, body.Role, body.PreferredLanguage, body.InvitationExpiresAt, body.EmailSent));

        var user = _db.Rows($"SELECT role_id, email_confirmed, coalesce(password_hash, ''), status, created_by FROM identity.users WHERE id = '{body.UserId}'").Single();
        Assert.Equal([SystemRoles.AcademicAdminId.ToString(), "False", "", "Active", admin.UserId.ToString()], user);
        Assert.Equal("Invitation", _db.Single($"SELECT purpose FROM identity.account_tokens WHERE user_id = '{body.UserId}' AND consumed_at IS NULL"));
        Assert.Equal(start.AddDays(7), _db.Instant($"SELECT expires_at FROM identity.account_tokens WHERE user_id = '{body.UserId}'"));

        var message = factory.Emails.SingleTo(email);
        var token = TokenOf(message);
        Assert.Contains($"https://frontend.test/bn/accept-invitation#token={token}", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("7 দিন", message.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain(token, json, StringComparison.Ordinal);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens t WHERE row_to_json(t)::text LIKE '%{token}%'"));

        var audit = _db.Rows($"SELECT outcome, actor_user_id, actor_role, metadata->>'role', metadata::text FROM audit.audit_logs WHERE action = 'identity.invitation_created' AND entity_id = '{body.UserId}'").Single();
        Assert.Equal(("Success", admin.UserId.ToString(), "SuperAdmin", "AcademicAdmin"), (audit[0], audit[1], audit[2], audit[3]));
        Assert.DoesNotContain(token, audit[4], StringComparison.Ordinal);
        Assert.DoesNotContain(email, audit[4], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task Create_WithoutTheInvitePermission_Is403_AndCreatesNothing(string role)
    {
        var caller = await TestSessions.CreateAsync(factory, role);
        var email = NewAddress();

        using var response = await CreateAsync(caller, email);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.users WHERE email = '{email}'"));
        Assert.Empty(factory.Emails.To(email));
    }

    [Fact]
    public async Task Create_Anonymous_Is401()
    {
        using var client = factory.CreateBrowserClient();

        using var response = await client.PostAsJsonAsync(CreatePath, new CreateInvitationRequest(NewAddress(), "X", null, InvitationTypes.AcademicAdmin));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("Student")]
    [InlineData("Marketing")]
    [InlineData("academicadmin")]
    [InlineData("")]
    public async Task Create_TypeOtherThanAcademicAdmin_Is400_AndCreatesNothing(string type)
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();

        using var response = await CreateAsync(admin, email, type: type);

        await AssertValidationFailedAsync(response, "type");
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.users WHERE email = '{email}'"));
    }

    [Fact]
    public async Task Create_ARoleInTheBody_IsIgnored_TheRoleComesFromTheType()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();
        var json = $$"""{"email":"{{email}}","fullName":"Sneaky","type":"AcademicAdmin","role":"SuperAdmin","roleId":"{{SystemRoles.SuperAdminId}}"}""";

        using var response = await SendAsync(HttpMethod.Post, CreatePath, admin, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(SystemRoles.AcademicAdminId.ToString(), _db.Single($"SELECT role_id FROM identity.users WHERE email = '{email}'"));
    }

    [Theory]
    [InlineData("not-an-email", "Name", null, "email")]
    [InlineData("ok@example.com", "", null, "fullName")]
    [InlineData("ok@example.com", "Name\u0007", null, "fullName")]
    [InlineData("ok@example.com", "Name", "fr", "preferredLanguage")]
    public async Task Create_InvalidShape_Is400(string email, string name, string? language, string field)
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await CreateAsync(admin, email, name, language);

        await AssertValidationFailedAsync(response, field);
    }

    [Fact]
    public async Task Create_ExistingEmail_InAnySpelling_Is409_AndRollsBackEverything()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var existing = await TestAccounts.CreateAsync(factory);
        var tokensBefore = _db.Single("SELECT count(*) FROM identity.account_tokens");

        using var response = await CreateAsync(admin, "  " + existing.Email.ToUpperInvariant() + " ");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("identity.account.email_taken", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(tokensBefore, _db.Single("SELECT count(*) FROM identity.account_tokens"));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.users WHERE normalized_email = '{existing.Email.ToUpperInvariant()}'"));
        Assert.Empty(factory.Emails.To(existing.Email.ToUpperInvariant()));
    }

    [Fact]
    public async Task Create_InParallel_ForOneAddress_CreatesExactlyOneAccount_AndAnswers409ToTheOthers()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => CreateAsync(admin, email))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.users WHERE email = '{email}'"));
        Assert.Single(factory.Emails.To(email));
    }

    [Fact]
    public async Task Create_EmailDeliveryFails_Still201_WithEmailSentFalse_AndTheInvitationCanBeResent()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();
        factory.Emails.Failure = new InvalidOperationException("SMTP outage");

        using var response = await CreateAsync(admin, email);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<InvitationResponse>(JsonOptions))!;
        Assert.False(body.EmailSent);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{body.UserId}' AND consumed_at IS NULL"));

        factory.Emails.Failure = null;
        using var resent = await ResendAsync(admin, body.UserId);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(TokenOf(factory.Emails.SingleTo(email)), FirstPassword)).StatusCode);
    }

    [Fact]
    public async Task Create_TheEmailIsSentAfterTheCommit()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = NewAddress();
        var observed = new List<string>();
        factory.Emails.OnSend = message =>
        {
            if (message.ToAddress == email)
            {
                observed.Add(_db.Single($"SELECT count(*) FROM identity.users u JOIN identity.account_tokens t ON t.user_id = u.id WHERE u.email = '{email}'"));
            }
        };

        await CreateAsync(admin, email);

        Assert.Equal(["1"], observed); // read on another connection while sending: already committed
    }

    // ---- Resend -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Resend_SupersedesTheEarlierLink_AndOnlyTheNewOneWorks()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, email, firstToken) = await InviteAsync(admin);

        using var resent = await ResendAsync(admin, userId);

        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        var json = await resent.Content.ReadAsStringAsync();
        var body = JsonSerializer.Deserialize<InvitationResponse>(json, JsonOptions)!;
        Assert.Equal((userId, email, "AcademicAdmin", true), (body.UserId, body.Email, body.Role, body.EmailSent));
        var secondToken = TokenOf(factory.Emails.To(email)[^1]);
        Assert.DoesNotContain(secondToken, json, StringComparison.Ordinal);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{userId}' AND consumed_at IS NULL"));
        Assert.Equal("1", _db.Single($"SELECT metadata->>'superseded' FROM audit.audit_logs WHERE action = 'identity.invitation_resent' AND entity_id = '{userId}'"));

        await AssertTokenInvalidAsync(await AcceptAsync(firstToken, FirstPassword));
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(secondToken, FirstPassword)).StatusCode);
    }

    [Fact]
    public async Task Resend_AfterAcceptance_UnknownId_OrANonInvitedAccount_Is404()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (accepted, _, token) = await InviteAsync(admin);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(token, FirstPassword)).StatusCode);
        var regular = await TestAccounts.CreateAsync(factory);
        var pendingSuperAdmin = await TestSessions.CreateAsync(factory); // a SuperAdmin without a password: never manageable

        foreach (var id in new[] { accepted, Guid.NewGuid(), regular.Id, pendingSuperAdmin.UserId })
        {
            using var response = await ResendAsync(admin, id);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("identity.invitation.not_found", body.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id IN ('{regular.Id}', '{pendingSuperAdmin.UserId}')"));
    }

    [Fact]
    public async Task Resend_ForABlockedPendingAccount_Is404()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, _, _) = await InviteAsync(admin);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked' WHERE id = '{userId}'");

        Assert.Equal(HttpStatusCode.NotFound, (await ResendAsync(admin, userId)).StatusCode);
    }

    [Fact]
    public async Task Resend_WithoutTheInvitePermission_Is403()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, _, _) = await InviteAsync(admin);
        var academicAdmin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        Assert.Equal(HttpStatusCode.Forbidden, (await ResendAsync(academicAdmin, userId)).StatusCode);
    }

    // ---- Accept -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Accept_SetsThePassword_ConfirmsTheEmail_KeepsTheRole_AndTheUserSignsInAfterwards()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, email, token) = await InviteAsync(admin);
        var stampBefore = _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{userId}'");

        using var response = await AcceptAsync(token, FirstPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith(AuthCookieNames.AccessToken + "=", StringComparison.Ordinal) || c.StartsWith(AuthCookieNames.RefreshToken + "=", StringComparison.Ordinal)));
        var user = _db.Rows($"SELECT email_confirmed, password_hash IS NOT NULL, role_id, security_stamp FROM identity.users WHERE id = '{userId}'").Single();
        Assert.Equal(["True", "True", SystemRoles.AcademicAdminId.ToString()], user[..3]);
        Assert.NotEqual(stampBefore, user[3]);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{userId}'"));

        using var signIn = await TestAccounts.LoginAsync(factory.CreateBrowserClient(), email, FirstPassword);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        Assert.Equal("AcademicAdmin", (await signIn.Content.ReadFromJsonAsync<MeResponse>())!.Role);

        var audit = _db.Rows($"SELECT outcome, actor_user_id, actor_role, metadata::text FROM audit.audit_logs WHERE action = 'identity.invitation_accepted' AND entity_id = '{userId}'").Single();
        Assert.Equal(("Success", userId.ToString(), "AcademicAdmin"), (audit[0], audit[1], audit[2]));
        Assert.DoesNotContain(FirstPassword, audit[3], StringComparison.Ordinal);
        Assert.DoesNotContain(token, audit[3], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "The password must be at least 10 characters long.")]
    [InlineData("bn", "পাসওয়ার্ডে কমপক্ষে 10টি অক্ষর থাকতে হবে।")]
    public async Task Accept_PasswordRejectedByThePolicy_Is400_AndTheLinkStaysUsable(string language, string message)
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, _, token) = await InviteAsync(admin);

        using var rejected = await AcceptAsync(token, "too-short", language);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using (var body = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync()))
        {
            Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
            Assert.Equal(message, body.RootElement.GetProperty("errors").GetProperty("password")[0].GetString());
        }

        Assert.Equal(["False", "False"], _db.Rows($"SELECT email_confirmed, password_hash IS NOT NULL FROM identity.users WHERE id = '{userId}'").Single());
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{userId}' AND consumed_at IS NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action IN ('identity.invitation_accepted', 'identity.invitation_accept_failed') AND entity_id = '{userId}'"));

        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(token, FirstPassword)).StatusCode);
    }

    [Fact]
    public async Task Accept_UnusableTokens_AllGetTheSameGenericAnswer_AndLeaveNoAudit()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var admin = await TestSessions.CreateAsync(factory);
        var (_, _, expired) = await InviteAsync(admin);
        factory.Clock.FreezeAt(start.AddDays(7));
        admin = await TestSessions.CreateAsync(factory); // the first session's access token expired with the jump
        var (_, _, used) = await InviteAsync(admin);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(used, FirstPassword)).StatusCode);
        var (supersededUser, _, superseded) = await InviteAsync(admin);
        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(admin, supersededUser)).StatusCode);
        var resetPurpose = await IssueAsync((await TestAccounts.CreateAsync(factory)).Id, AccountTokenPurpose.PasswordReset);
        var failedBefore = _db.Single("SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.invitation_accept_failed'");

        string[] tokens = ["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "not-a-token", expired, used, superseded, resetPurpose];
        var bodies = new List<string>();
        foreach (var token in tokens)
        {
            using var response = await AcceptAsync(token, FirstPassword);
            bodies.Add(await AssertTokenInvalidAsync(response));
        }

        Assert.Single(bodies.Distinct());
        Assert.Equal(failedBefore, _db.Single("SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.invitation_accept_failed'"));

        // A password-reset token does not accept an invitation, and an invitation token does not reset a password.
        var (_, _, invitation) = await InviteAsync(admin);
        using var crossed = await SendAsync(HttpMethod.Post, "/api/v1/auth/reset-password", null, JsonContent.Create(new ResetPasswordRequest(invitation, FirstPassword)));
        await AssertTokenInvalidAsync(crossed);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(invitation, FirstPassword)).StatusCode);
    }

    [Fact]
    public async Task Accept_ForAnAccountBlockedAfterTheInvitation_UsesUpTheToken_AndItStaysRejectedAfterUnblocking()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, _, token) = await InviteAsync(admin);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked' WHERE id = '{userId}'");

        var blocked = await AssertTokenInvalidAsync(await AcceptAsync(token, FirstPassword));

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{userId}' AND consumed_at IS NULL"));
        Assert.Equal(["False", "False"], _db.Rows($"SELECT email_confirmed, password_hash IS NOT NULL FROM identity.users WHERE id = '{userId}'").Single());
        var audit = _db.Rows($"SELECT outcome, metadata->>'reason', metadata::text FROM audit.audit_logs WHERE action = 'identity.invitation_accept_failed' AND entity_id = '{userId}'").Single();
        Assert.Equal(("Failure", "account_inactive"), (audit[0], audit[1]));
        Assert.DoesNotContain(token, audit[2], StringComparison.Ordinal);

        _db.Execute($"UPDATE identity.users SET status = 'Active' WHERE id = '{userId}'");
        Assert.Equal(blocked, await AssertTokenInvalidAsync(await AcceptAsync(token, FirstPassword)));
    }

    [Fact]
    public async Task Accept_InParallel_WithOneToken_SucceedsExactlyOnce()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var (userId, email, token) = await InviteAsync(admin);
        var passwords = Enumerable.Range(0, 6).Select(i => $"parallel-accept-password-{i}").ToArray();

        var responses = await Task.WhenAll(passwords.Select(password => Task.Run(() => AcceptAsync(token, password))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        var winner = passwords[Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.NoContent)];
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), email, winner)).StatusCode);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.invitation_accepted' AND entity_id = '{userId}'"));
    }

    [Fact]
    public async Task ResendAndAccept_InParallel_NeverFailWithAServerError_AndEndConsistent()
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var round = 0; round < 5; round++)
        {
            var (userId, _, token) = await InviteAsync(admin);

            var responses = await Task.WhenAll(
                Task.Run(() => AcceptAsync(token, FirstPassword)),
                Task.Run(() => ResendAsync(admin, userId)),
                Task.Run(() => ResendAsync(admin, userId)));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            var accepted = responses[0].StatusCode == HttpStatusCode.NoContent;
            var state = _db.Rows($"SELECT email_confirmed, password_hash IS NOT NULL FROM identity.users WHERE id = '{userId}'").Single();
            Assert.Equal(accepted ? ["True", "True"] : ["False", "False"], state);
            Assert.Equal(accepted ? "0" : "1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{userId}' AND consumed_at IS NULL"));
        }
    }

    // ---- Protections ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(CreatePath)]
    [InlineData("/api/v1/users/00000000-0000-0000-0000-000000000001/invitations/resend")]
    [InlineData(AcceptPath)]
    public async Task Endpoints_WithoutACsrfToken_Are403(string path)
    {
        var admin = await TestSessions.CreateAsync(factory);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(BodyFor(path)) };
        request.Headers.Add("Origin", TestFrontend.Origin);
        request.Headers.Add("Cookie", admin.Cookie);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CreatePath, null)]
    [InlineData(CreatePath, "https://evil.example")]
    [InlineData(AcceptPath, null)]
    [InlineData(AcceptPath, "https://evil.example")]
    public async Task Endpoints_WithoutAnAllowedOrigin_Are403(string path, string? origin)
    {
        var admin = await TestSessions.CreateAsync(factory);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var csrf = await TestFrontend.FetchCsrfAsync(client, admin.Cookie);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(BodyFor(path)) };
        request.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.origin_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"token":"","password":"a-good-password-1"}""", "token")]
    [InlineData("""{"token":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","password":""}""", "password")]
    public async Task Accept_InvalidShape_Is400(string json, string field)
    {
        using var client = factory.CreateBrowserClient();

        using var response = await client.PostAsync(AcceptPath, new StringContent(json, Encoding.UTF8, "application/json"));

        await AssertValidationFailedAsync(response, field);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static object BodyFor(string path) => path == AcceptPath
        ? new AcceptInvitationRequest("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", FirstPassword)
        : new CreateInvitationRequest("someone@example.com", "Someone", null, InvitationTypes.AcademicAdmin);

    private static string NewAddress() => $"invitee-{Guid.NewGuid():N}@example.com";

    private Task<HttpResponseMessage> CreateAsync(TestSessions.SignedIn caller, string email, string name = "Invited Teacher", string? language = "en", string type = InvitationTypes.AcademicAdmin) =>
        SendAsync(HttpMethod.Post, CreatePath, caller, JsonContent.Create(new CreateInvitationRequest(email, name, language, type)));

    private Task<HttpResponseMessage> ResendAsync(TestSessions.SignedIn caller, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/invitations/resend", caller, null);

    private Task<HttpResponseMessage> AcceptAsync(string token, string password, string language = "en") =>
        SendAsync(HttpMethod.Post, AcceptPath, null, JsonContent.Create(new AcceptInvitationRequest(token, password)), language);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestSessions.SignedIn? caller, HttpContent? content, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("Accept-Language", language);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Invites a new AcademicAdmin and returns its id, address and the token from the (captured) email.</summary>
    private async Task<(Guid UserId, string Email, string Token)> InviteAsync(TestSessions.SignedIn admin)
    {
        var email = NewAddress();
        using var response = await CreateAsync(admin, email);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<InvitationResponse>(JsonOptions))!;
        return (body.UserId, email, TokenOf(factory.Emails.SingleTo(email)));
    }

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var issued = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
        return issued.Value;
    }

    private static async Task<string> AssertTokenInvalidAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.token_invalid", body.RootElement.GetProperty("code").GetString());
        return body.RootElement.GetProperty("title").GetString() + "|" + body.RootElement.GetProperty("detail").GetString() + "|" + body.RootElement.GetProperty("status").GetInt32();
    }

    private static async Task AssertValidationFailedAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _), $"errors.{field}");
    }

    private static string TokenOf(EmailMessage email) => TokenPattern().Match(email.TextBody).Groups[1].Value;

    [GeneratedRegex("#token=([A-Za-z0-9_-]{43})")]
    private static partial Regex TokenPattern();
}
