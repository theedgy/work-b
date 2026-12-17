import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import * as api from "@rezerwo/api-client";
import BookingPage from "../components/BookingPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@rezerwo/api-client")>();
  return { ...actual, getRooms: vi.fn(actual.getRooms), getBookings: vi.fn(actual.getBookings), getAvailability: vi.fn(actual.getAvailability) };
});

describe("booking load errors", () => {
  it("tells the user to refresh when the room list fails to load", async () => {
    vi.mocked(api.getRooms).mockRejectedValueOnce(new Error("offline"));
    render(<BookingPage />);
    expect(await screen.findByRole("alert")).toHaveTextContent(/^Nie udało się pobrać listy sal\. Odśwież stronę\.$/);
  });

  it("tells the user to refresh when their bookings fail to load", async () => {
    vi.mocked(api.getBookings).mockRejectedValueOnce(new Error("offline"));
    render(<BookingPage />);
    expect(await screen.findByRole("alert")).toHaveTextContent(/^Nie udało się pobrać Twoich rezerwacji\. Odśwież stronę\.$/);
  });

  it("tells the user to choose the room again when availability fails to load", async () => {
    vi.mocked(api.getAvailability).mockRejectedValueOnce(new Error("offline"));
    render(<BookingPage />);
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Wisła" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/^Nie udało się pobrać zajętości sali\. Wybierz salę jeszcze raz\.$/);
  });
});
