namespace JobAggregator.DataAccess.Entities;

/// <summary>An account's CV for applying by email. One per account; uploading again replaces it.</summary>
public sealed class UserCv
{
    public Guid AppUserId { get; set; }
    /// <summary>The name shown to the user and used for the attachment.</summary>
    public string FileName { get; set; } = "";
    /// <summary>Private object key, always under cvs/{AppUserId}/. Never sent to the browser.</summary>
    public string S3Key { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime UploadedAt { get; set; }
}

/// <summary>An account's cover letter template, with {{ho_ten}}, {{ten_cong_ty}} and {{vi_tri}}.</summary>
public sealed class UserApplyTemplate
{
    public Guid AppUserId { get; set; }
    public string Body { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Permission to send mail from the account's Gmail (scope gmail.send), granted once. Only the encrypted refresh
/// token is kept; access tokens are fetched per send and never stored.
/// </summary>
public sealed class UserGmailConnection
{
    public Guid AppUserId { get; set; }
    public string GoogleEmail { get; set; } = "";
    public string EncryptedRefreshToken { get; set; } = "";
    public DateTime ConnectedAt { get; set; }
    /// <summary>Set when Google refused the token (revoked, password changed, unused for 6 months).</summary>
    public bool NeedsReconnect { get; set; }
}

/// <summary>A pending "Kết nối Gmail": ties Google's redirect back to the account, with the PKCE verifier.</summary>
public sealed class GmailOAuthState
{
    public string State { get; set; } = "";
    public Guid AppUserId { get; set; }
    public string CodeVerifier { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

/// <summary>One application sent by email. Used for the daily limit and as the user's own record.</summary>
public sealed class ApplicationEmail
{
    public const string Sent = "sent";
    public const string Failed = "failed";

    public Guid Id { get; set; }
    public Guid AppUserId { get; set; }
    /// <summary>Null once the job itself is deleted; the record of the send stays.</summary>
    public Guid? JobPostId { get; set; }
    public string ToEmail { get; set; } = "";
    public string Subject { get; set; } = "";
    public string? GmailMessageId { get; set; }
    public string Status { get; set; } = Sent;
    public DateTime CreatedAt { get; set; }
}
