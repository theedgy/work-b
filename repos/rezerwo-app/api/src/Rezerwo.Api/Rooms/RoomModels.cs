namespace Rezerwo.Api.Rooms;

public sealed record Room(
    int id,
    int office_id,
    string name,
    int capacity,
    int hourly_rate_minor,
    string[]? equipment,
    bool is_active,
    int weekly_booking_count
);

public sealed record Office(
    int id,
    string code,
    string name,
    string time_zone,
    string opens_at,
    string closes_at
);

public sealed record RoomBlockRequest(
    DateTimeOffset startsAtUtc,
    DateTimeOffset endsAtUtc,
    string reason
);

public sealed record RoomBlock(
    int id,
    int roomId,
    DateTimeOffset startsAtUtc,
    DateTimeOffset endsAtUtc,
    string reason
);

public sealed record RoomRequest(
    int officeId,
    string name,
    int capacity,
    int hourlyRateMinor,
    string[]? equipment
);
