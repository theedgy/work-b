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

describe("office bookings export", () => {
  it("requests the CSV for the office id and names the file by office code and range", async () => {
    vi.stubEnv("NEXT_PUBLIC_API_URL", "http://localhost:5078");
    vi.stubEnv("NEXT_PUBLIC_USER_ID", "7");
    const fetchMock = vi.fn().mockResolvedValue(new Response("Sala;Tytuł;Organizator;Początek;Koniec\r\n", { status: 200, headers: { "Content-Type": "text/csv" } }));
    vi.stubGlobal("fetch", fetchMock);

    const { exportOfficeBookings } = await import("./index");
    const result = await exportOfficeBookings("Lizbona", "2026-12-14", "2026-12-20");

    expect(result.fileName).toBe("rezerwacje-LIS-2026-12-14-2026-12-20.csv");
    expect(result.content.size).toBe(new TextEncoder().encode("Sala;Tytuł;Organizator;Początek;Koniec\r\n").length);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5078/admin/bookings/export?officeId=2&from=2026-12-14&to=2026-12-20", { headers: { "X-User-Id": "7" } });
  });

  it("rejects when the API refuses the export", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(JSON.stringify({ code: "invalid_range" }), { status: 422 })));

    const { exportOfficeBookings } = await import("./index");

    await expect(exportOfficeBookings("Warszawa", "2026-12-21", "2026-12-20")).rejects.toThrow("422");
  });
});
