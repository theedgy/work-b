import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { exportOfficeBookings } from "@rezerwo/api-client";
import AdminPage from "../components/AdminPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@rezerwo/api-client")>()),
  exportOfficeBookings: vi.fn(),
}));

describe("booking export", () => {
  afterEach(() => { vi.mocked(exportOfficeBookings).mockReset(); vi.restoreAllMocks(); });

  it("downloads the CSV of the office selected in the panel for the chosen days", async () => {
    const content = new Blob(["Sala;Tytuł;Organizator;Początek;Koniec\r\n"], { type: "text/csv" });
    vi.mocked(exportOfficeBookings).mockResolvedValue({ fileName: "rezerwacje-LIS-2026-12-14-2026-12-20.csv", content });
    const createObjectURL = vi.fn().mockReturnValue("blob:csv");
    const revokeObjectURL = vi.fn();
    Object.assign(URL, { createObjectURL, revokeObjectURL });
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      expect(this.download).toBe("rezerwacje-LIS-2026-12-14-2026-12-20.csv");
      expect(this.href).toBe("blob:csv");
    });
    render(<AdminPage />);

    fireEvent.click(screen.getByRole("button", { name: "Lizbona" }));
    fireEvent.change(screen.getByLabelText("Dzień początkowy"), { target: { value: "2026-12-14" } });
    fireEvent.change(screen.getByLabelText("Dzień końcowy"), { target: { value: "2026-12-20" } });
    fireEvent.click(screen.getByRole("button", { name: "Pobierz CSV" }));

    await vi.waitFor(() => expect(click).toHaveBeenCalledTimes(1));
    expect(exportOfficeBookings).toHaveBeenCalledWith("Lizbona", "2026-12-14", "2026-12-20");
    expect(createObjectURL).toHaveBeenCalledWith(content);
    expect(revokeObjectURL).toHaveBeenCalledWith("blob:csv");
    expect(screen.queryByText("Nie udało się pobrać pliku CSV z rezerwacjami.")).not.toBeInTheDocument();
  });

  it("shows a message when the download fails", async () => {
    vi.mocked(exportOfficeBookings).mockRejectedValue(new Error("API request failed (403)"));
    render(<AdminPage />);

    fireEvent.click(screen.getByRole("button", { name: "Pobierz CSV" }));

    expect(await screen.findByText("Nie udało się pobrać pliku CSV z rezerwacjami.")).toBeInTheDocument();
  });
});
