import { afterEach, describe, expect, it, vi } from "vitest";

afterEach(() => {
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
  vi.resetModules();
});

describe("API response mapping", () => {
  it("maps rooms and uses the seeded employee as the default user", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify([
      { id: 5, office_id: 1, name: "Pilica", capacity: 2, hourly_rate_minor: 2000, equipment: null, is_active: true, weekly_booking_count: 7 },
    ]), { status: 200, headers: { "Content-Type": "application/json" } }));
    vi.stubGlobal("fetch", fetchMock);

    const { getRooms } = await import("./index");
    await expect(getRooms()).resolves.toEqual([
      { id: "5", name: "Pilica", office: "Warszawa", capacity: 2, equipment: null, hourlyRateMinor: 2000, weeklyBookingCount: 7 },
    ]);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5078/rooms", expect.objectContaining({
      headers: expect.objectContaining({ "X-User-Id": "1" }),
    }));
  });

  it("maps bookings, availability and created booking responses", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify([
        { id: 101, room_id: 1, organizer_id: 1, cost_center_id: 1, title: "Planowanie", attendees_count: 3, starts_at_utc: "2026-11-25T09:00:00Z", ends_at_utc: "2026-11-25T10:00:00Z", status: "confirmed" },
      ]), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify([
        { startsAtUtc: "2026-11-25T09:00:00Z", endsAtUtc: "2026-11-25T10:00:00Z" },
      ]), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ id: 102, room_id: 1, organizer_id: 1, title: "Nowe", attendees_count: 2, starts_at_utc: "2026-11-26T09:00:00Z", ends_at_utc: "2026-11-26T10:00:00Z", status: "confirmed" }), { status: 201 }));
    vi.stubGlobal("fetch", fetchMock);

    const { createBooking, getAvailability, getBookings } = await import("./index");
    await expect(getBookings(true)).resolves.toEqual([
      { id: "101", roomId: "1", roomName: "Wisła", office: "Warszawa", startsAt: "2026-11-25T09:00:00Z", endsAt: "2026-11-25T10:00:00Z", title: "Planowanie", attendees: 3, status: "confirmed" },
    ]);
    await expect(getAvailability("1", "2026-11-25")).resolves.toEqual([{ startsAt: "2026-11-25T09:00:00Z", endsAt: "2026-11-25T10:00:00Z" }]);
    await expect(createBooking({ roomId: "1", date: "2026-11-26", startsAt: "09:00", endsAt: "10:00", title: "Nowe", attendees: 2 })).resolves.toEqual({ id: "102" });
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/bookings", expect.objectContaining({
      body: JSON.stringify({ roomId: 1, title: "Nowe", attendeesCount: 2, startsAtUtc: new Date("2026-11-26T09:00:00").toISOString(), endsAtUtc: new Date("2026-11-26T10:00:00").toISOString() }),
    }));
  });
});

describe("room blocks API", () => {
  it("reads office blocks, creates and removes a block", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const block = { id: 3, roomId: 7, startsAtUtc: "2026-12-18T10:00:00+00:00", endsAtUtc: "2026-12-18T12:00:00+00:00", reason: "Serwis" };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify([block]), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(block), { status: 201 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);

    const { createRoomBlock, deleteRoomBlock, getRoomBlocks } = await import("./index");
    const mapped = { id: "3", roomId: "7", startsAt: "2026-12-18T10:00:00+00:00", endsAt: "2026-12-18T12:00:00+00:00", reason: "Serwis" };
    await expect(getRoomBlocks("Lizbona")).resolves.toEqual([mapped]);
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/admin/blocks?officeId=2", expect.anything());
    await expect(createRoomBlock({ roomId: "7", startsAt: "2026-12-18T10:00:00.000Z", endsAt: "2026-12-18T12:00:00.000Z", reason: "Serwis" })).resolves.toEqual(mapped);
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/admin/rooms/7/blocks", expect.objectContaining({
      method: "POST",
      body: JSON.stringify({ startsAtUtc: "2026-12-18T10:00:00.000Z", endsAtUtc: "2026-12-18T12:00:00.000Z", reason: "Serwis" }),
    }));
    await expect(deleteRoomBlock("3")).resolves.toBeUndefined();
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/admin/blocks/3", expect.objectContaining({ method: "DELETE" }));
  });

  it("exposes the domain code of a ProblemDetails error", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubGlobal("fetch", vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ status: 409, code: "room_blocked" }), { status: 409 }))
      .mockResolvedValueOnce(new Response("", { status: 500 })));

    const { ApiError, createBooking } = await import("./index");
    const input = { roomId: "2", date: "2026-12-18", startsAt: "15:00", endsAt: "16:00", title: "Spotkanie", attendees: 2 };
    await expect(createBooking(input)).rejects.toEqual(expect.objectContaining({ status: 409, code: "room_blocked" }));
    const failure = await createBooking(input).catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(ApiError);
    expect(failure).toEqual(expect.objectContaining({ status: 500, code: undefined }));
  });
});
