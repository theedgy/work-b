import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import BookingPage from "../components/BookingPage";
describe("booking page", () => { it("shows rooms and the office filter", () => { render(<BookingPage />); expect(screen.getByRole("heading", { name: "Rezerwacja sali" })).toBeInTheDocument(); expect(screen.getByText("Wisła")).toBeInTheDocument(); expect(screen.getByLabelText("Biuro")).toBeInTheDocument(); }); });
describe("booking interactions", () => {
  it("filters by office, then shows the selected room form", async () => {
    render(<BookingPage />);

    fireEvent.change(screen.getAllByLabelText("Biuro")[0], { target: { value: "Lizbona" } });

    expect(screen.queryByText("Wisła")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Tejo" }));

    expect(await screen.findByRole("heading", { name: "Rezerwacja: Tejo" })).toBeInTheDocument();
    expect(screen.getByLabelText("Data rezerwacji")).toBeInTheDocument();
    expect(screen.getByLabelText("Początek")).toBeInTheDocument();
    expect(screen.getByLabelText("Koniec")).toBeInTheDocument();
  });

  it("creates a booking and displays it in Moje rezerwacje", async () => {
    render(<BookingPage />);
    fireEvent.click(screen.getByRole("button", { name: "Wybierz Wisła" }));

    fireEvent.change(await screen.findByLabelText("Tytuł spotkania"), { target: { value: "Przegląd budżetu" } });
    fireEvent.change(screen.getByLabelText("Uczestnicy"), { target: { value: "5" } });
    fireEvent.change(screen.getByLabelText("Początek"), { target: { value: "10:00" } });
    fireEvent.change(screen.getByLabelText("Koniec"), { target: { value: "11:00" } });
    fireEvent.click(screen.getByRole("button", { name: "Zarezerwuj" }));

    expect(await screen.findByRole("status")).toHaveTextContent("Rezerwacja została utworzona.");
    expect(await screen.findByRole("heading", { name: "Moje rezerwacje" })).toBeInTheDocument();
    expect(screen.getByText("Przegląd budżetu")).toBeInTheDocument();
  });

  it("shows plain-language hints before and after choosing a room", async () => {
    render(<BookingPage />);

    expect(screen.getByRole("heading", { name: "Wybierz salę" })).toBeInTheDocument();
    expect(screen.getByText("Wybierz salę z listy. Zobaczysz, kiedy jest wolna.")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Wybierz Wisła" }));

    expect(await screen.findByLabelText("Tytuł spotkania")).toHaveAttribute("placeholder", "Np. Spotkanie zespołu");
  });
});
