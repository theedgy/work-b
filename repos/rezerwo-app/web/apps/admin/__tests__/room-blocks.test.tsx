import React from "react";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, createRoomBlock, deleteRoomBlock } from "@rezerwo/api-client";
import AdminPage from "../components/AdminPage";
import { blockErrorMessage, formatBlockRange } from "../components/room-blocks";

vi.mock("@rezerwo/api-client", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@rezerwo/api-client")>();
  return { ...actual, createRoomBlock: vi.fn(actual.createRoomBlock), deleteRoomBlock: vi.fn(actual.deleteRoomBlock) };
});

afterEach(() => vi.clearAllMocks());

const roomCell = (room: string) => screen.getByText(room, { selector: ".cell-room" }).closest("td")!;

async function blockRoom(room: string, startsAt: string, endsAt: string, reason: string) {
  const form = screen.getByRole("button", { name: "Zablokuj salę" }).closest("form")!;
  const option = await within(form).findByRole("option", { name: room });
  fireEvent.change(within(form).getByLabelText("Sala"), { target: { value: option.getAttribute("value") } });
  fireEvent.change(within(form).getByLabelText("Początek blokady"), { target: { value: startsAt } });
  fireEvent.change(within(form).getByLabelText("Koniec blokady"), { target: { value: endsAt } });
  fireEvent.change(within(form).getByLabelText("Powód"), { target: { value: reason } });
  fireEvent.click(within(form).getByRole("button", { name: "Zablokuj salę" }));
}

describe("room blocks in the admin panel", () => {
  it("blocks a room in office time, shows the block next to the room and removes it", async () => {
    render(<AdminPage />);
    await blockRoom("Odra", "2026-12-18T14:00", "2026-12-18T18:00", "Przegląd projektora");

    expect(await within(roomCell("Odra")).findByText("Blokada: 18 gru, 14:00–18:00 · Przegląd projektora", { exact: false })).toBeInTheDocument();
    expect(createRoomBlock).toHaveBeenCalledWith({ roomId: "odra", startsAt: "2026-12-18T13:00:00.000Z", endsAt: "2026-12-18T17:00:00.000Z", reason: "Przegląd projektora" });
    expect(within(roomCell("Wisła")).queryByText(/Blokada/)).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Zdejmij blokadę Odra, 18 gru, 14:00–18:00" }));
    await vi.waitFor(() => expect(within(roomCell("Odra")).queryByText(/Blokada/)).not.toBeInTheDocument());
    expect(deleteRoomBlock).toHaveBeenCalledWith("block-odra-2026-12-18T13:00:00.000Z");
  });

  it("converts Lisbon office time to UTC", async () => {
    render(<AdminPage />);
    fireEvent.click(screen.getByRole("button", { name: "Lizbona" }));
    await blockRoom("Tejo", "2026-07-18T10:00", "2026-07-18T12:00", "Serwis");

    expect(await within(roomCell("Tejo")).findByText(/18 lip, 10:00–12:00/)).toBeInTheDocument();
    expect(createRoomBlock).toHaveBeenCalledWith(expect.objectContaining({ startsAt: "2026-07-18T09:00:00.000Z", endsAt: "2026-07-18T11:00:00.000Z" }));
  });

  it("shows why the block was not created", async () => {
    vi.mocked(createRoomBlock).mockRejectedValueOnce(new ApiError(409, "booking_conflict"));
    render(<AdminPage />);
    await blockRoom("Odra", "2026-12-18T10:00", "2026-12-18T13:00", "Serwis");

    expect(await screen.findByRole("alert")).toHaveTextContent("W tym czasie sala ma potwierdzoną rezerwację.");
    expect(within(roomCell("Odra")).queryByText(/Blokada/)).not.toBeInTheDocument();
  });
});

describe("blockErrorMessage", () => {
  it("maps domain codes and falls back for unknown errors", () => {
    expect(blockErrorMessage(new ApiError(409, "block_conflict"), "x")).toBe("W tym czasie sala ma już inną blokadę.");
    expect(blockErrorMessage(new ApiError(422, "invalid_time"), "x")).toBe("Koniec blokady musi być późniejszy niż jej początek i niż bieżąca chwila.");
    expect(blockErrorMessage(new ApiError(500, undefined), "x")).toBe("x");
    expect(blockErrorMessage(new Error("network"), "x")).toBe("x");
  });
});

describe("formatBlockRange", () => {
  it("shows one day once and both days for a multi-day block", () => {
    expect(formatBlockRange("2026-12-18T13:00:00Z", "2026-12-18T17:00:00Z", "Europe/Warsaw")).toBe("18 gru, 14:00–18:00");
    expect(formatBlockRange("2026-12-20T10:00:00Z", "2026-12-22T10:00:00Z", "Europe/Warsaw")).toBe("20 gru, 11:00 – 22 gru, 11:00");
  });
});
