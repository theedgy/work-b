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

  it("maps waitlist entries, error codes and empty responses", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const entry = { id: 3, roomId: 2, title: "Przegląd", attendeesCount: 4, startsAtUtc: "2026-12-02T11:00:00Z", endsAtUtc: "2026-12-02T12:00:00Z", status: "offered", position: 1, offerExpiresAtUtc: "2026-12-01T09:30:00Z" };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify([entry]), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ status: 409, code: "booking_conflict" }), { status: 409 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ id: 140, room_id: 2, status: "confirmed" }), { status: 201 }));
    vi.stubGlobal("fetch", fetchMock);

    const { acceptWaitlistOffer, ApiError, createBooking, getWaitlist, leaveWaitlist } = await import("./index");
    await expect(getWaitlist()).resolves.toEqual([
      { id: "3", roomId: "2", roomName: "Odra", office: "Warszawa", title: "Przegląd", attendees: 4, startsAt: "2026-12-02T11:00:00Z", endsAt: "2026-12-02T12:00:00Z", status: "offered", position: 1, offerExpiresAt: "2026-12-01T09:30:00Z" },
    ]);
    const conflict = createBooking({ roomId: "2", date: "2026-12-02", startsAt: "12:00", endsAt: "13:00", title: "Przegląd", attendees: 4 });
    await expect(conflict).rejects.toBeInstanceOf(ApiError);
    await expect(conflict).rejects.toMatchObject({ status: 409, code: "booking_conflict" });
    await expect(leaveWaitlist("3")).resolves.toBeUndefined();
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/waitlist/3", expect.objectContaining({ method: "DELETE" }));
    await expect(acceptWaitlistOffer("3")).resolves.toEqual({ id: "140" });
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/waitlist/3/accept", expect.objectContaining({ method: "POST" }));
  });

  it("sends the form data when joining the waitlist", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify({ id: 4, roomId: 2, title: "Przegląd", attendeesCount: 4, startsAtUtc: "2026-12-02T11:00:00Z", endsAtUtc: "2026-12-02T12:00:00Z", status: "waiting", position: 2, offerExpiresAtUtc: null }), { status: 201 }));
    vi.stubGlobal("fetch", fetchMock);

    const { joinWaitlist } = await import("./index");
    await expect(joinWaitlist({ roomId: "2", date: "2026-12-02", startsAt: "12:00", endsAt: "13:00", title: "Przegląd", attendees: 4 })).resolves.toMatchObject({ id: "4", status: "waiting", position: 2, offerExpiresAt: null });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5078/waitlist", expect.objectContaining({
      method: "POST",
      body: JSON.stringify({ roomId: 2, title: "Przegląd", attendeesCount: 4, startsAtUtc: new Date("2026-12-02T12:00:00").toISOString(), endsAtUtc: new Date("2026-12-02T13:00:00").toISOString() }),
    }));
  });
});
