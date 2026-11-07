namespace LearningPlatform.Application.Identity.Invitations;

/// <summary>Audit actions of the invitation use cases (security-zone §9, S1.4e).</summary>
public static class InvitationAuditEvents
{
    /// <summary>
    /// An account was created with an invitation (S1.4e). Actor: the inviter; entity: the new user; metadata:
    /// <c>role</c>, <c>expiresAt</c>. Covers "account created" and "invitation sent" (the email follows the commit).
    /// </summary>
    public const string Created = "identity.invitation_created";

    /// <summary>A pending invitation was sent again (S1.4e); metadata: <c>superseded</c> earlier links, <c>expiresAt</c>.</summary>
    public const string Resent = "identity.invitation_resent";

    /// <summary>An invitation was accepted (S1.4e): password set, email confirmed. Actor and entity: the user.</summary>
    public const string Accepted = "identity.invitation_accepted";

    /// <summary>
    /// A valid invitation token was presented for an account that can no longer accept it (S1.4e, as for resets):
    /// the token is consumed for good. Entity: the user; metadata: <c>reason</c>.
    /// </summary>
    public const string AcceptFailed = "identity.invitation_accept_failed";
}
