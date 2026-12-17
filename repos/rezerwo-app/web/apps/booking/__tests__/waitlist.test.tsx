import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { WaitlistEntry } from "@rezerwo/api-client";
import BookingPage from "../components/BookingPage";

const api = vi.hoisted(() => ({
  createBooking: vi.fn(),
  getWaitlist: vi.fn(),
  joinWaitlist: vi.fn(),
  acceptWaitlistOffer: vi.fn(),
  leaveWaitlist: vi.fn(),
}));

vi.mock("@rezerwo/api-client", async (importOriginal) => ({ ...(await importOriginal<typeof import("@rezerwo/api-client")>()), ...api }));

const waiting: WaitlistEntry = { id: "7", roomId: "2", roomName: "Odra", office: "Warszawa", title: "Przegląd", attendees: 4, startsAt: "2030-01-15T11:00:00Z", endsAt: "2030-01-15T12:00:00Z", status: "waiting", position: 2, offerExpiresAt: null };
const offered: WaitlistEntry = { ...waiting, id: "8", title: "Retro", status: "offered", position: 1, offerExpiresAt: "2030-01-15T09:30:00Z" };

beforeEach(async () => {
  vi.resetAllMocks();
  const { ApiError } = await vi.importActual<typeof import("@rezerwo/api-client")>("@rezerwo/api-client");
  api.createBooking.mockRejectedValue(new ApiError(409, "booking_conflict"));
  api.getWaitlist.mockResolvedValue([]);
});

function fillForm() {
  fireEvent.change(screen.getByLabelText("Tytuł spotkania"), { target: { value: "Przegląd" } });
  fireEvent.change(screen.getByLabelText("Uczestnicy"), { target: { value: "4" } });
  fireEvent.change(screen.getByLabelText("Początek"), { target: { value: "12:00" } });
  fireEvent.change(screen.getByLabelText("Koniec"), { target: { value: "13:00" } });
}

describe("waitlist", () => {
  it("offers to join the waitlist with the form data when the slot is taken", async () => {
    api.joinWaitlist.mockResolvedValue({ ...waiting, position: 1 });
    render(<BookingPage />);
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Odra" }));
    await screen.findByLabelText("Tytuł spotkania");
    fillForm();

    fireEvent.click(screen.getByRole("button", { name: "Zarezerwuj" }));
    fireEvent.click(await screen.findByRole("button", { name: "Zapisz się na listę oczekujących" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Twoje miejsce w kolejce: 1.");
    expect(api.joinWaitlist).toHaveBeenCalledWith(expect.objectContaining({ roomId: "odra", title: "Przegląd", attendees: 4, startsAt: "12:00", endsAt: "13:00" }));
    expect(screen.getByText("Miejsce w kolejce: 1")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows other booking errors without the waitlist proposal", async () => {
    api.createBooking.mockRejectedValue(new Error("offline"));
    render(<BookingPage />);
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Odra" }));
    await screen.findByLabelText("Tytuł spotkania");
    fillForm();

    fireEvent.click(screen.getByRole("button", { name: "Zarezerwuj" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Nie udało się utworzyć rezerwacji.");
    expect(screen.queryByRole("button", { name: "Zapisz się na listę oczekujących" })).not.toBeInTheDocument();
  });

  it("accepts an offer into Moje rezerwacje", async () => {
    api.getWaitlist.mockResolvedValue([offered]);
    api.acceptWaitlistOffer.mockResolvedValue({ id: "501" });
    render(<BookingPage />);

    expect(await screen.findByText(/Oferta ważna do \d{2}:\d{2}\./)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Przyjmij" }));

    expect(await screen.findByText("Nie czekasz na żaden termin.")).toBeInTheDocument();
    expect(api.acceptWaitlistOffer).toHaveBeenCalledWith("8");
    expect(screen.getByText("Retro")).toBeInTheDocument();
  });

  it("removes the entry after resigning or declining", async () => {
    api.getWaitlist.mockResolvedValue([waiting, offered]);
    api.leaveWaitlist.mockResolvedValue(undefined);
    render(<BookingPage />);

    fireEvent.click(await screen.findByRole("button", { name: "Zrezygnuj" }));
    expect(await screen.findByText("Zapisy: 1")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Odrzuć" }));

    expect(await screen.findByText("Nie czekasz na żaden termin.")).toBeInTheDocument();
    expect(api.leaveWaitlist.mock.calls).toEqual([["7"], ["8"]]);
  });
});
