using System.Net;
using System.Net.Http.Headers;
using System.Text;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// The timed-test API served by a REAL Kestrel server on a loopback port (not the in-memory test server), reached as from
/// the production TLS-terminating proxy, with the answer-save limit lowered to <see cref="AnswerSavePermits"/> per minute.
/// </summary>
public sealed class KestrelTimedTestApiFactory : TimedTestApiFactory, ILoopbackKestrelHost
{
    public const int AnswerSavePermits = 4;

    public KestrelTimedTestApiFactory() => UseKestrel(options => options.Listen(IPAddress.Loopback, 0));

    public Uri LoopbackAddress
    {
        get
        {
            StartServer();
            return new Uri(Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:TestAnswerSave:PermitLimit", AnswerSavePermits.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// L6.3 answer saves at the actual HTTP boundary (Kestrel over a socket): the MCQ save accepts at most 16 KB and the CQ
/// save at most 64 KB of request body, with or without a declared <c>Content-Length</c>; a larger body is answered
/// <c>413 request.too_large</c> before it is bound, so nothing is stored and no rate-limit permit is used; bodies at the
/// limit still save; authentication and the CSRF checks still come first; and the shared per-Student save limit answers
/// <c>429</c> with <c>Retry-After</c> over real HTTP.
/// </summary>
public sealed class AnswerSaveHttpBoundaryTests(KestrelTimedTestApiFactory factory) : IClassFixture<KestrelTimedTestApiFactory>
{
    private const int McqLimit = 16 * 1024;
    private const int CqLimit = 64 * 1024;

    private readonly AssessmentTestKit _kit = new(factory);

    [Fact]
    public async Task OversizedSaves_Get413OverRealHttp_WithOrWithoutContentLength_StoreNothing_BodiesAtTheLimitSave_AndTheSaveLimitStillApplies()
    {
        var (attempt, student) = await StartMixedAttemptAsync();
        var mcq = attempt.Questions.Single(question => question.ContentType == "McqQuestion");
        var cq = attempt.Questions.Single(question => question.ContentType == "CqQuestion");
        var mcqUrl = $"/api/v1/me/test-attempts/{attempt.Id}/answers/{mcq.Position}";
        var cqUrl = $"/api/v1/me/test-attempts/{attempt.Id}/cq-answers/{cq.Position}/parts/{cq.CqParts!.Single().PartId}";
        var (first, second) = (mcq.Options[0].Id, mcq.Options[1].Id);

        // Save 1 (MCQ, small) and save 2 (MCQ, exactly 16 KB): both stored.
        await ReadAsync<StudentTestAttemptResponse>(await SendAsync(mcqUrl, student, Json($"{{\"optionIds\":[\"{first}\"]}}")));
        var atMcqLimit = Padded($"{{\"optionIds\":[\"{second}\"]}}", McqLimit);
        await ReadAsync<StudentTestAttemptResponse>(await SendAsync(mcqUrl, student, Json(atMcqLimit)));
        Assert.Equal(second.ToString(), McqSelection(attempt.Id));

        // One byte over 16 KB with a Content-Length, and a larger chunked body without one: 413, the selection unchanged.
        await AssertTooLargeAsync(await SendAsync(mcqUrl, student, Json(Padded($"{{\"optionIds\":[\"{first}\"]}}", McqLimit + 1))));
        await AssertTooLargeAsync(await SendAsync(mcqUrl, student, Chunked(Padded($"{{\"optionIds\":[\"{first}\"]}}", 3 * McqLimit))));
        Assert.Equal(second.ToString(), McqSelection(attempt.Id));

        // Save 3 (CQ, small) and save 4 (CQ, exactly 64 KB: the longest answer, 5,000 Bangla letters JSON-escaped to 30 KB,
        // so the MCQ's 16 KB limit is not the CQ's): both stored.
        await ReadAsync<StudentTestAttemptResponse>(await SendAsync(cqUrl, student, Json("{\"text\":\"first answer\"}")));
        var longest = new string('অ', 5000);
        var atCqLimit = Padded($"{{\"text\":\"{string.Concat(Enumerable.Repeat("\\u0985", 5000))}\"}}", CqLimit);
        Assert.True(Encoding.UTF8.GetByteCount(atCqLimit[..atCqLimit.TrimEnd().Length]) > McqLimit);
        await ReadAsync<StudentTestAttemptResponse>(await SendAsync(cqUrl, student, Json(atCqLimit)));
        Assert.Equal(longest, CqAnswer(attempt.Id));

        // One byte over 64 KB with a Content-Length, and a larger chunked body: 413, the answer unchanged.
        await AssertTooLargeAsync(await SendAsync(cqUrl, student, Json(Padded("{\"text\":\"replaced\"}", CqLimit + 1))));
        await AssertTooLargeAsync(await SendAsync(cqUrl, student, Chunked(Padded("{\"text\":\"replaced\"}", 2 * CqLimit))));
        Assert.Equal(longest, CqAnswer(attempt.Id));

        // The four refused bodies used no permit: the shared MCQ/CQ limit (4 per minute here) is reached by the four saves
        // above, so the next save, of either kind, is 429 with Retry-After over real HTTP and changes nothing.
        using var limited = await SendAsync(cqUrl, student, Json("{\"text\":\"fifth\"}"));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Contains(ErrorCodes.RateLimitExceeded, await limited.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await AssertProblemAsync(await SendAsync(mcqUrl, student, Json($"{{\"optionIds\":[\"{first}\"]}}")), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimitExceeded);
        Assert.Equal((second.ToString(), longest), (McqSelection(attempt.Id), CqAnswer(attempt.Id)));
    }

    [Fact]
    public async Task OversizedSaves_StillAnswerAuthenticationAndCsrfFirst_OverRealHttp()
    {
        var (attempt, student) = await StartMixedAttemptAsync();
        var cq = attempt.Questions.Single(question => question.ContentType == "CqQuestion");
        var cqUrl = $"/api/v1/me/test-attempts/{attempt.Id}/cq-answers/{cq.Position}/parts/{cq.CqParts!.Single().PartId}";
        var oversized = Padded("{\"text\":\"x\"}", CqLimit + 1);

        // No session: 401, not 413.
        await AssertProblemAsync(await SendAsync(cqUrl, caller: null, Json(oversized)), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        // A session, the frontend Origin, but no CSRF token: 403 from the CSRF check, not 413.
        using var raw = factory.CreateRawLoopbackClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, cqUrl) { Content = Json(oversized) };
        request.Headers.Add("Cookie", student.Cookie);
        request.Headers.Add("Origin", TestFrontend.Origin);
        using var response = await raw.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, CqAnswer(attempt.Id));
    }

    /// <summary>A published test with one reserved MCQ (three options) and one single-part CQ, open now, and a Student's attempt.</summary>
    private async Task<(StudentTestAttemptResponse Attempt, TestSessions.SignedIn Student)> StartMixedAttemptAsync()
    {
        var api = _kit.Api;
        var classId = AcademicReferenceData.ClassId(8);
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage);
        var subject = _kit.PublishedSubject(classId);
        var mcq = await _kit.PublishAsync(author, reviewer,
            await _kit.CreateQuestionAsync(author, "Subject", subject, $"Boundary MCQ {Guid.NewGuid()}", correct: [0], optionCount: 3));
        await ReadAsync<QuestionReservationResponse>(await api.SendAsync(HttpMethod.Put, $"/api/v1/tests/question-reservations/{mcq.Item.Id}", author,
            new SetQuestionReservationRequest(true)));
        var cq = await _kit.PublishAsync(author, reviewer, await ReadAsync<ContentItemDetailResponse>(await api.SendAsync(HttpMethod.Post, "/api/v1/content/cq-questions", author,
            new CreateCqQuestionRequest("Subject", subject, [new(_kit.DefaultLanguage, "Boundary CQ", "Stem")], "Easy", [],
                [new CqPartInput(2, [new(_kit.DefaultLanguage, "Prompt")], [new(_kit.DefaultLanguage, "Model")], [])])), HttpStatusCode.Created));
        var now = factory.Clock.GetUtcNow();
        var draft = await ReadAsync<TestResponse>(await api.SendAsync(HttpMethod.Post, "/api/v1/tests", author, new CreateTestRequest(
            "Subject", subject, [new(_kit.DefaultLanguage, $"Boundary test {Guid.NewGuid()}", null)], 5, now.AddMinutes(-1), now.AddMinutes(10), 1,
            [mcq.Item.Id, cq.Item.Id])), HttpStatusCode.Created);
        var test = await ReadAsync<TestResponse>(await api.SendAsync(HttpMethod.Post, $"/api/v1/tests/{draft.Id}/publish", reviewer, new TestActionRequest(draft.Version)));

        var student = await _kit.StudentAsync(classId);
        factory.Entitlements.Grant(student.UserId, classId);
        var attempt = await ReadAsync<StudentTestAttemptResponse>(await api.SendAsync(HttpMethod.Post, $"/api/v1/me/tests/{test.Id}/attempts", student, language: _kit.DefaultLanguage));
        return (attempt, student);
    }

    /// <summary>A PUT through the browser client (Origin and CSRF token added) over the loopback socket.</summary>
    private async Task<HttpResponseMessage> SendAsync(string path, TestSessions.SignedIn? caller, HttpContent content)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = content };
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        var response = await client.SendAsync(request);
        if (content is UnknownLengthContent)
        {
            Assert.True(request.Headers.TransferEncodingChunked);
            Assert.Null(request.Content!.Headers.ContentLength);
        }

        return response;
    }

    private static async Task AssertTooLargeAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    /// <summary>JSON padded with trailing whitespace (still valid JSON) to exactly <paramref name="bytes"/> UTF-8 bytes.</summary>
    private static string Padded(string json, int bytes) => json + new string(' ', bytes - Encoding.UTF8.GetByteCount(json));

    /// <summary>A body with a declared <c>Content-Length</c>.</summary>
    private static ByteArrayContent Json(string json)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        return content;
    }

    /// <summary>A body without a <c>Content-Length</c>: sent with <c>Transfer-Encoding: chunked</c>.</summary>
    private static UnknownLengthContent Chunked(string json) => new(Encoding.UTF8.GetBytes(json));

    private string McqSelection(Guid attemptId) => _kit.Api.Db.Single(
        $"SELECT coalesce(array_to_string(selected_option_ids, ','), '') FROM assessment.test_attempt_answers WHERE attempt_id = '{attemptId}' AND cardinality(option_order) > 0");

    private string CqAnswer(Guid attemptId) => _kit.Api.Db.Single(
        $"SELECT coalesce(answer_text, '') FROM assessment.test_attempt_cq_parts WHERE attempt_id = '{attemptId}'");

    private sealed class UnknownLengthContent : HttpContent
    {
        private readonly byte[] _bytes;

        public UnknownLengthContent(byte[] bytes)
        {
            _bytes = bytes;
            Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            // Several writes, so the body really arrives as a sequence of chunks.
            foreach (var chunk in _bytes.Chunk(4096))
            {
                await stream.WriteAsync(chunk);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
