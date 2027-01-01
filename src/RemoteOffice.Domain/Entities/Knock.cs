namespace RemoteOffice.Domain.Entities;

/// <summary>A request to enter someone's room. Holds its own state rules.</summary>
public class Knock
{
    public static readonly TimeSpan RingTime = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SnoozeTime = TimeSpan.FromMinutes(5);
    public const int MaxReasonLength = 140;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid FromUserId { get; set; }
    public Guid ToUserId { get; set; }
    public string? Reason { get; set; }
    public KnockStatus Status { get; set; } = KnockStatus.Pending;
    /// <summary>True while the knock waits because the target is in Focus or outside work hours.</summary>
    public bool Queued { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the knock started ringing (null while queued).</summary>
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public DateTimeOffset? SnoozedUntil { get; set; }
    public Guid? CallSessionId { get; set; }

    public static Knock Create(Guid tenantId, Guid from, Guid to, string? reason, DateTimeOffset now)
    {
        if (from == to) throw new DomainException("You can't knock on your own door.");
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmed is { Length: > MaxReasonLength }) trimmed = trimmed[..MaxReasonLength];
        return new Knock { TenantId = tenantId, FromUserId = from, ToUserId = to, Reason = trimmed, CreatedAt = now };
    }

    public bool IsOpen => Status is KnockStatus.Pending or KnockStatus.Snoozed;

    public void Deliver(DateTimeOffset now)
    {
        EnsureOpen();
        Queued = false;
        Status = KnockStatus.Pending;
        DeliveredAt = now;
    }

    public void Queue()
    {
        EnsureOpen();
        Queued = true;
        DeliveredAt = null;
    }

    public void Answer(KnockAnswer answer, DateTimeOffset now)
    {
        // A held (queued) knock can be answered too: the person may let someone in outside their work hours.
        if (Status != KnockStatus.Pending)
            throw new DomainException("This knock is no longer ringing.");
        Queued = false;
        RespondedAt = now;
        switch (answer)
        {
            case KnockAnswer.Accept:
                Status = KnockStatus.Accepted;
                break;
            case KnockAnswer.Decline:
                Status = KnockStatus.Declined;
                break;
            case KnockAnswer.InFiveMinutes:
                Status = KnockStatus.Snoozed;
                SnoozedUntil = now + SnoozeTime;
                break;
            default:
                throw new DomainException("Unknown answer.");
        }
    }

    public void Cancel(Guid byUserId)
    {
        if (byUserId != FromUserId) throw new DomainException("Only the person who knocked can cancel.");
        EnsureOpen();
        Status = KnockStatus.Cancelled;
    }

    /// <summary>Ringing knocks expire after <see cref="RingTime"/>. Queued knocks never expire here.</summary>
    public bool ShouldExpire(DateTimeOffset now) =>
        Status == KnockStatus.Pending && !Queued && DeliveredAt is { } d && now - d >= RingTime;

    /// <summary>A snoozed knock rings again when the snooze ends.</summary>
    public bool ShouldRingAgain(DateTimeOffset now) =>
        Status == KnockStatus.Snoozed && SnoozedUntil is { } s && now >= s;

    public void Expire()
    {
        if (Status == KnockStatus.Pending) Status = KnockStatus.Expired;
    }

    private void EnsureOpen()
    {
        if (!IsOpen) throw new DomainException("This knock is already closed.");
    }
}

public class DomainException(string message) : Exception(message);
