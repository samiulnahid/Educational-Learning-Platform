namespace LearningPlatform.Domain.Identity;

/// <summary>Length limits of account fields, shared by validation and the database mapping.</summary>
public static class AccountLimits
{
    public const int EmailMaxLength = 256;
    public const int FullNameMaxLength = 200;
    public const int StatusReasonMaxLength = 500;
}
