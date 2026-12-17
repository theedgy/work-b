import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ApiError, createBooking } from "@rezerwo/api-client";
import BookingPage from "../components/BookingPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@rezerwo/api-client")>();
  return { ...actual, createBooking: vi.fn(actual.createBooking) };
});

async function book() {
  render(<BookingPage />);
  fireEvent.click(screen.getByRole("button", { name: "Wybierz Odra" }));
  fireEvent.change(await screen.findByLabelText("Tytuł spotkania"), { target: { value: "Spotkanie" } });
  fireEvent.change(screen.getByLabelText("Początek"), { target: { value: "15:00" } });
  fireEvent.change(screen.getByLabelText("Koniec"), { target: { value: "16:00" } });
  fireEvent.click(screen.getByRole("button", { name: "Zarezerwuj" }));
}

describe("booking a blocked room", () => {
  it("tells the employee that the room is out of service", async () => {
    vi.mocked(createBooking).mockRejectedValueOnce(new ApiError(409, "room_blocked"));
    await book();
    expect(await screen.findByRole("alert")).toHaveTextContent("Sala jest w tym czasie wyłączona z rezerwacji.");
  });

  it("keeps the generic message for other conflicts", async () => {
    vi.mocked(createBooking).mockRejectedValueOnce(new ApiError(409, "booking_conflict"));
    await book();
    expect(await screen.findByRole("alert")).toHaveTextContent("Nie udało się utworzyć rezerwacji. Sprawdź termin i spróbuj ponownie.");
  });
});
