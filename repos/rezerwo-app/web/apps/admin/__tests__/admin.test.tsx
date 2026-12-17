import React from "react";
import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import AdminPage from "../components/AdminPage";
describe("admin page", () => { it("shows the two manager screens", () => { render(<AdminPage />); expect(screen.getByRole("heading", { name: "Sale biura" })).toBeInTheDocument(); expect(screen.getByRole("heading", { name: "Rezerwacje biura" })).toBeInTheDocument(); }); });
describe("page header", () => {
  it("names the office overview and keeps the eyebrow and description", () => {
    render(<AdminPage />);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(/^Przegląd biura$/);
    expect(screen.getByText("Panel office managera")).toBeInTheDocument();
    expect(screen.getByText("Sale i rezerwacje biura w Warszawie.")).toBeInTheDocument();
    expect(screen.queryByText("Panel administracyjny")).not.toBeInTheDocument();
  });
});
