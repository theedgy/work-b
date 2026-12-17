namespace Rezerwo.Api.Waitlist;

public sealed record WaitlistEntry(
    int id,
    int room_id,
    int user_id,
    string title,
    int attendees_count,
    DateTimeOffset starts_at_utc,
    DateTimeOffset ends_at_utc,
    string status,
    DateTimeOffset created_at_utc,
    DateTimeOffset? offer_expires_at_utc,
    int? booking_id
);

public sealed record WaitlistEntryResponse(
    int id,
    int roomId,
    string title,
    int attendeesCount,
    DateTimeOffset startsAtUtc,
    DateTimeOffset endsAtUtc,
    string status,
    int position,
    DateTimeOffset? offerExpiresAtUtc
);
