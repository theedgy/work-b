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

describe("booking cancellation", () => {
  const booking = { id: "101", roomId: "odra", roomName: "Odra", office: "Warszawa", startsAt: "2026-12-03T09:00:00Z", endsAt: "2026-12-03T10:00:00Z", title: "Planowanie", attendees: 3, status: "confirmed" as const };

  it("reads the refund and cancels through the API", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ refundPercent: 50, refundMinor: 4000, feeMinor: 4000 }), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ refundPercent: 50, refundMinor: 4000, feeMinor: 4000 }), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);

    const { cancelBooking, getCancellationQuote } = await import("./index");
    await expect(getCancellationQuote(booking)).resolves.toEqual({ refundPercent: 50, refundMinor: 4000, feeMinor: 4000 });
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/bookings/101/cancellation", expect.not.objectContaining({ method: expect.anything() }));
    await expect(cancelBooking(booking)).resolves.toEqual({ refundPercent: 50, refundMinor: 4000, feeMinor: 4000 });
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5078/bookings/101/cancel", expect.objectContaining({ method: "POST" }));
  });

  it("rejects when the booking is already cancelled", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_MODE", "api");
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(JSON.stringify({ status: 409, code: "already_cancelled" }), { status: 409 })));

    const { cancelBooking } = await import("./index");
    await expect(cancelBooking(booking)).rejects.toThrow("409");
  });

  it("applies the refund thresholds in mock mode", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    try {
      const { getCancellationQuote } = await import("./index");
      vi.setSystemTime(new Date("2026-12-01T09:00:00Z"));
      await expect(getCancellationQuote(booking)).resolves.toEqual({ refundPercent: 100, refundMinor: 8000, feeMinor: 0 });
      vi.setSystemTime(new Date("2026-12-01T09:00:01Z"));
      await expect(getCancellationQuote(booking)).resolves.toEqual({ refundPercent: 50, refundMinor: 4000, feeMinor: 4000 });
      vi.setSystemTime(new Date("2026-12-02T09:00:01Z"));
      await expect(getCancellationQuote(booking)).resolves.toEqual({ refundPercent: 0, refundMinor: 0, feeMinor: 8000 });
    } finally {
      vi.useRealTimers();
    }
  });
});
