import React from "react";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Booking } from "@rezerwo/api-client";
import { formatOfficeSlot } from "@rezerwo/date-utils";
import AdminPage from "../components/AdminPage";
import { nextBooking } from "../components/next-booking";

const booking = (id: string, startsAt: string, endsAt: string, status: Booking["status"] = "confirmed", roomId = "wisla"): Booking =>
  ({ id, roomId, roomName: "Wisła", office: "Warszawa", startsAt, endsAt, title: id, attendees: 2, status });

describe("nextBooking", () => {
  const now = new Date("2026-12-17T10:30:00Z");

  it("picks the earliest confirmed booking that has not ended, including one in progress", () => {
    const bookings = [
      booking("later", "2026-12-18T09:00:00Z", "2026-12-18T10:00:00Z"),
      booking("ongoing", "2026-12-17T10:00:00Z", "2026-12-17T11:00:00Z"),
      booking("ended", "2026-12-17T09:00:00Z", "2026-12-17T10:30:00Z"),
    ];
    expect(nextBooking(bookings, "wisla", now)?.id).toBe("ongoing");
  });

  it("skips cancelled bookings and other rooms", () => {
    const bookings = [
      booking("cancelled", "2026-12-18T09:00:00Z", "2026-12-18T10:00:00Z", "cancelled"),
      booking("other-room", "2026-12-18T08:00:00Z", "2026-12-18T09:00:00Z", "confirmed", "odra"),
      booking("kept", "2026-12-19T11:00:00Z", "2026-12-19T12:00:00Z"),
    ];
    expect(nextBooking(bookings, "wisla", now)?.id).toBe("kept");
    expect(nextBooking(bookings.slice(0, 1), "wisla", now)).toBeUndefined();
  });
});

describe("formatOfficeSlot", () => {
  it("formats day and hours in the office time zone", () => {
    expect(formatOfficeSlot("2026-12-18T09:00:00Z", "2026-12-18T10:00:00Z", "Europe/Warsaw")).toBe("18 gru, 10:00–11:00");
    expect(formatOfficeSlot("2026-12-18T10:00:00Z", "2026-12-18T11:00:00Z", "Europe/Lisbon")).toBe("18 gru, 10:00–11:00");
  });
});

describe("rooms table", () => {
  afterEach(() => vi.useRealTimers());

  const cellFor = (room: string) => {
    const row = screen.getByText(room, { selector: ".cell-room" }).closest("tr")!;
    const cells = within(row).getAllByRole("cell");
    return cells[cells.length - 1];
  };

  it("shows the next booking of each room as the last column", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2026-11-23T09:30:00Z"));
    render(<AdminPage />);
    expect(await screen.findByText("23 lis, 10:00–11:00")).toBeInTheDocument();
    const table = screen.getByText("Wisła", { selector: ".cell-room" }).closest("table")!;
    expect(within(table).getAllByRole("columnheader").map((th) => th.textContent)).toEqual(["Sala", "Pojemność", "Stawka", "Wyposażenie", "Najbliższa rezerwacja"]);
    expect(cellFor("Narew")).toHaveTextContent("24 lis, 12:00–13:00");
    expect(cellFor("Odra")).toHaveTextContent("brak");

    fireEvent.click(screen.getByRole("button", { name: "Lizbona" }));
    expect(cellFor("Tejo")).toHaveTextContent("23 lis, 13:00–14:30");
    expect(cellFor("Sado")).toHaveTextContent("brak");
  });
});
