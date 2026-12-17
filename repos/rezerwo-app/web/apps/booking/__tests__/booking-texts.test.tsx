import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import BookingPage from "../components/BookingPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@rezerwo/api-client")>();
  return {
    ...actual,
    getBookings: vi.fn().mockResolvedValue([]),
    createBooking: vi.fn().mockRejectedValue(new Error("conflict")),
  };
});

describe("booking page texts", () => {
  it("shows the page heading and the hint below it", () => {
    render(<BookingPage />);

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Zarezerwuj salę");
    expect(screen.getByText("Wybierz dzień i salę, a zobaczysz, kiedy jest wolna.")).toBeInTheDocument();
  });

  it("suggests the next step when there are no upcoming bookings", async () => {
    render(<BookingPage />);

    expect(await screen.findByText("Nie masz nadchodzących rezerwacji. Wybierz salę z listy i zarezerwuj termin.")).toBeInTheDocument();
  });

  it("keeps the form heading and tells what to check when booking fails", async () => {
    render(<BookingPage />);
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Odra" }));

    expect(await screen.findByRole("heading", { name: "Rezerwacja: Odra" })).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Tytuł spotkania"), { target: { value: "Retro" } });
    fireEvent.change(screen.getByLabelText("Liczba uczestników"), { target: { value: "3" } });
    fireEvent.change(screen.getByLabelText("Początek"), { target: { value: "12:00" } });
    fireEvent.change(screen.getByLabelText("Koniec"), { target: { value: "13:00" } });
    fireEvent.click(screen.getByRole("button", { name: "Zarezerwuj" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Nie udało się zarezerwować sali. Sprawdź, czy termin jest wolny i czy do początku zostało co najmniej 30 minut.");
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });
});
