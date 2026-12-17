import React from "react";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Booking } from "@rezerwo/api-client";
import { cancelBooking, getBookings, getCancellationQuote } from "@rezerwo/api-client";
import BookingPage from "../components/BookingPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@rezerwo/api-client")>()),
  getBookings: vi.fn(),
  getCancellationQuote: vi.fn(),
  cancelBooking: vi.fn(),
}));

const inThirtyHours = new Date(Date.now() + 30 * 3_600_000);
const booking: Booking = { id: "301", roomId: "odra", roomName: "Odra", office: "Warszawa", startsAt: inThirtyHours.toISOString(), endsAt: new Date(inThirtyHours.getTime() + 3_600_000).toISOString(), title: "Retrospektywa", attendees: 4, status: "confirmed" };
const quote = { refundPercent: 50, refundMinor: 4000, feeMinor: 4000 };

async function bookingRow() {
  return (await screen.findByRole("heading", { name: "Retrospektywa" })).closest("article") as HTMLElement;
}

describe("booking cancellation", () => {
  beforeEach(() => {
    vi.mocked(getBookings).mockReset().mockResolvedValue([booking]);
    vi.mocked(getCancellationQuote).mockReset().mockResolvedValue(quote);
    vi.mocked(cancelBooking).mockReset().mockResolvedValue(quote);
  });

  it("shows the refund before cancelling and lets the employee back out", async () => {
    render(<BookingPage />);
    fireEvent.click(within(await bookingRow()).getByRole("button", { name: "Anuluj" }));

    const confirm = await screen.findByRole("group", { name: "Anulowanie: Retrospektywa" });
    expect(confirm).toHaveTextContent("50% · 40 zł");
    expect(getCancellationQuote).toHaveBeenCalledWith(booking);

    fireEvent.click(within(confirm).getByRole("button", { name: "Nie anuluj" }));

    expect(screen.queryByRole("group", { name: "Anulowanie: Retrospektywa" })).not.toBeInTheDocument();
    expect(within(await bookingRow()).getByText("Potwierdzona")).toBeInTheDocument();
    expect(cancelBooking).not.toHaveBeenCalled();
  });

  it("marks the booking as cancelled after confirmation", async () => {
    render(<BookingPage />);
    fireEvent.click(within(await bookingRow()).getByRole("button", { name: "Anuluj" }));
    fireEvent.click(await screen.findByRole("button", { name: "Potwierdź anulowanie" }));

    expect(await within(await bookingRow()).findByText("Anulowana")).toBeInTheDocument();
    expect(cancelBooking).toHaveBeenCalledWith(booking);
    expect(within(await bookingRow()).queryByRole("button", { name: "Anuluj" })).not.toBeInTheDocument();
  });

  it("shows zero refund in złoty", async () => {
    vi.mocked(getCancellationQuote).mockResolvedValue({ refundPercent: 0, refundMinor: 0, feeMinor: 8000 });
    render(<BookingPage />);
    fireEvent.click(within(await bookingRow()).getByRole("button", { name: "Anuluj" }));

    expect(await screen.findByRole("group", { name: "Anulowanie: Retrospektywa" })).toHaveTextContent("0% · 0 zł");
  });

  it("shows a message when cancelling fails", async () => {
    vi.mocked(cancelBooking).mockRejectedValue(new Error("API request failed (409)"));
    render(<BookingPage />);
    fireEvent.click(within(await bookingRow()).getByRole("button", { name: "Anuluj" }));
    fireEvent.click(await screen.findByRole("button", { name: "Potwierdź anulowanie" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Nie udało się anulować rezerwacji.");
    expect(within(await bookingRow()).getByText("Potwierdzona")).toBeInTheDocument();
  });

  it("does not offer cancelling a booking that already started", async () => {
    const started = new Date(Date.now() - 600_000);
    vi.mocked(getBookings).mockResolvedValue([{ ...booking, startsAt: started.toISOString(), endsAt: new Date(started.getTime() + 3_600_000).toISOString() }]);
    render(<BookingPage />);

    expect(within(await bookingRow()).queryByRole("button", { name: "Anuluj" })).not.toBeInTheDocument();
  });
});
