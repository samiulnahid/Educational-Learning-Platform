using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Application.Identity.TwoFactor.RecoveryCodes;
using LearningPlatform.Application.Identity.TwoFactor.Verify;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S2.5 rules without a database: the approved constants, entity guards, validators, redaction and audit names.</summary>
public sealed class TwoFactorUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Hash = new byte[TokenHash.Length];

    [Fact]
    public void Policy_IsExactlyTheApprovedOne()
    {
        Assert.Equal((6, 30, 1, 10, 20), (TwoFactorPolicy.CodeDigits, TwoFactorPolicy.PeriodSeconds, TwoFactorPolicy.AllowedSkewSteps, TwoFactorPolicy.RecoveryCodeCount, TwoFactorPolicy.SecretBytes));
        Assert.Equal(TimeSpan.FromMinutes(5), TwoFactorPolicy.ChallengeLifetime);
        Assert.True(TwoFactorPolicy.IsRequiredFor(SystemRoles.SuperAdmin));
        Assert.All(new[] { SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student, "superadmin", "" },
            role => Assert.False(TwoFactorPolicy.IsRequiredFor(role)));
    }

    [Fact]
    public void Challenge_RefusesWhatTheApprovedDesignForbids()
    {
        var user = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(Guid.Empty, TwoFactorChallengePurpose.Verify, Hash, Hash, null, Now, Now.AddMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Verify, Hash, Hash, null, Now, Now));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Verify, Hash, Hash, null, Now, Now.AddMinutes(5).AddTicks(1)));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Verify, Hash, Hash, "protected", Now, Now.AddMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Setup, Hash, Hash, "", Now, Now.AddMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Setup, new byte[31], Hash, null, Now, Now.AddMinutes(1)));
        Assert.Throws<ArgumentException>(() => new TwoFactorChallenge(user, TwoFactorChallengePurpose.Setup, Hash, new byte[33], null, Now, Now.AddMinutes(1)));

        var valid = new TwoFactorChallenge(user, TwoFactorChallengePurpose.Setup, Hash, Hash, "protected", Now, Now.AddMinutes(5));
        Assert.Equal((user, TwoFactorChallengePurpose.Setup, Now.AddMinutes(5), (DateTimeOffset?)null), (valid.UserId, valid.Purpose, valid.ExpiresAt, valid.ConsumedAt));
    }

    [Fact]
    public void RecoveryCode_AndSession_Guards()
    {
        Assert.Throws<ArgumentException>(() => new RecoveryCode(Guid.Empty, Hash, Now));
        Assert.Throws<ArgumentException>(() => new RecoveryCode(Guid.NewGuid(), new byte[16], Now));
        Assert.Null(new RecoveryCode(Guid.NewGuid(), Hash, Now).ConsumedAt);

        Assert.False(new Session(Guid.NewGuid(), Hash, Now, Now.AddDays(1), null, null).MfaVerified);
        Assert.True(new Session(Guid.NewGuid(), Hash, Now, Now.AddDays(1), null, null, mfaVerified: true).MfaVerified);
    }

    public static TheoryData<string?, string?, bool> VerifyShapes => new()
    {
        { "123456", null, true },
        { null, "ABCD-EFGH-IJKL-MNOP", true },
        { "123456", "ABCD-EFGH-IJKL-MNOP", false },
        { null, null, false },
        { " ", "  ", false },
        { new string('1', 17), null, false },
        { null, new string('A', 41), false },
    };

    [Theory]
    [MemberData(nameof(VerifyShapes))]
    public void VerifyRequest_NeedsExactlyOneBoundedCode(string? code, string? recoveryCode, bool valid)
    {
        Assert.Equal(valid, new TwoFactorVerifyRequestValidator().Validate(new TwoFactorVerifyRequest(code, recoveryCode)).IsValid);
    }

    [Fact]
    public void EnableAndRegenerateRequests_AreBounded()
    {
        Assert.True(new TwoFactorEnableRequestValidator().Validate(new TwoFactorEnableRequest("123 456")).IsValid);
        Assert.False(new TwoFactorEnableRequestValidator().Validate(new TwoFactorEnableRequest("")).IsValid);
        Assert.False(new TwoFactorEnableRequestValidator().Validate(new TwoFactorEnableRequest(new string('1', 17))).IsValid);
        Assert.True(new RegenerateRecoveryCodesRequestValidator().Validate(new RegenerateRecoveryCodesRequest("a-password", "123456")).IsValid);
        Assert.False(new RegenerateRecoveryCodesRequestValidator().Validate(new RegenerateRecoveryCodesRequest("", "123456")).IsValid);
        Assert.False(new RegenerateRecoveryCodesRequestValidator().Validate(new RegenerateRecoveryCodesRequest("a-password", "")).IsValid);
        Assert.False(new RegenerateRecoveryCodesRequestValidator().Validate(new RegenerateRecoveryCodesRequest(new string('p', 513), "123456")).IsValid);
    }

    [Fact]
    public void EverySecretCarryingType_HidesItsSecretsInToString()
    {
        const string secret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
        const string code = "424242";
        const string recovery = "ABCD-EFGH-IJKL-MNOP";
        const string token = "challenge-token-value-0123456789abcdefghijk";
        object[] values =
        [
            new TwoFactorVerifyRequest(code, recovery),
            new TwoFactorSetupResponse(secret, $"otpauth://totp/x?secret={secret}", Now),
            new TwoFactorEnableRequest(code),
            new RegenerateRecoveryCodesRequest("the-password-1", code),
            new RecoveryCodesResponse([recovery]),
            new IssuedTwoFactorChallenge(token, TwoFactorChallengePurpose.Verify, Now),
            new ConsumedTwoFactorChallenge(Guid.NewGuid(), Now, true, "protected-" + secret),
            new PendingTotpSecret(secret, $"otpauth://totp/x?secret={secret}", "protected"),
            new NewRecoveryCodes([recovery], 10),
            new VerifyTwoFactorCommand(token, code, recovery, Guid.NewGuid(), "refresh-token-value"),
            new ResetSuperAdminTwoFactorCommand("root@example.com", "root@example.com"),
        ];

        foreach (var value in values)
        {
            var text = value.ToString()!;
            foreach (var forbidden in new[] { secret, code, recovery, token, "the-password-1", "refresh-token-value", "root@example.com" })
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void AuditMetadata_KeepsTheCountsReadable_AndActionNamesAreValid()
    {
        var json = AuditRedactor.ToJson(new Dictionary<string, object?>
        {
            ["step"] = "verify",
            ["reason"] = "replayed_code",
            ["method"] = TwoFactorAuditEvents.MethodRecoveryCode,
            ["remainingCodes"] = 9,
            ["codesIssued"] = 10,
            ["codesRemoved"] = 10,
            ["revokedSessions"] = 2,
            ["source"] = ResetSuperAdminTwoFactorHandler.Source,
        })!;
        Assert.DoesNotContain(AuditRedactor.RedactedValue, json, StringComparison.Ordinal);

        // Had a secret been put under such a key, the redactor would remove it.
        Assert.Contains(AuditRedactor.RedactedValue, AuditRedactor.ToJson(new Dictionary<string, object?> { ["totpSecret"] = "x", ["recoveryCode"] = "y" })!, StringComparison.Ordinal);

        foreach (var action in new[]
        {
            TwoFactorAuditEvents.Required, TwoFactorAuditEvents.Failed, TwoFactorAuditEvents.SetupStarted, TwoFactorAuditEvents.Enabled,
            TwoFactorAuditEvents.RecoveryCodeUsed, TwoFactorAuditEvents.RecoveryCodesRegenerated, TwoFactorAuditEvents.SuperAdminReset,
        })
        {
            Assert.True(AuditEvent.IsValidAction(action), action);
        }
    }

    [Fact]
    public void MayContinue_RequiresEveryCondition()
    {
        var challenge = new ConsumedTwoFactorChallenge(Guid.NewGuid(), Now.AddMinutes(1), true, null);
        var account = new TwoFactorAccount(challenge.UserId, SystemRoles.SuperAdmin, "a@b.c", "A", null, AccountStatus.Active, null, false, true, []);

        Assert.True(TwoFactorRules.MayContinue(account, challenge, requireEnabled: true, Now));
        Assert.False(TwoFactorRules.MayContinue(null, challenge, true, Now));
        Assert.False(TwoFactorRules.MayContinue(account, challenge, requireEnabled: false, Now));
        Assert.False(TwoFactorRules.MayContinue(account with { Status = AccountStatus.Blocked }, challenge, true, Now));
        Assert.False(TwoFactorRules.MayContinue(account with { IsLockedOut = true }, challenge, true, Now));
        Assert.False(TwoFactorRules.MayContinue(account with { Role = SystemRoles.AcademicAdmin }, challenge, true, Now));
        Assert.False(TwoFactorRules.MayContinue(account, challenge with { SecurityStampMatches = false }, true, Now));
    }

    [Theory]
    [InlineData("root@example.com", "")]
    [InlineData("root@example.com", "yes")]
    [InlineData("root@example.com", "ROOT@example.com")]
    [InlineData("", "")]
    public async Task BreakGlass_WithoutExactConfirmation_TouchesNothing(string email, string confirmation)
    {
        // Every dependency throws when used: the refusal happens before any of them.
        var handler = new ResetSuperAdminTwoFactorHandler(null!, null!, null!, null!, null!);

        var result = await handler.HandleAsync(new ResetSuperAdminTwoFactorCommand(email, confirmation));

        Assert.Equal("identity.two_factor_reset.not_confirmed", result.Error!.Code);
    }
}
