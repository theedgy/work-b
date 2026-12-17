import React from "react";
import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import AdminPage from "../components/AdminPage";
describe("admin page", () => { it("shows the two manager screens", () => { render(<AdminPage />); expect(screen.getByRole("heading", { name: "Sale biura" })).toBeInTheDocument(); expect(screen.getByRole("heading", { name: "Rezerwacje biura" })).toBeInTheDocument(); }); });

describe("office stats", () => {
  it("explains what each number counts", () => {
    const { container } = render(<AdminPage />);
    const stats = Array.from(container.querySelectorAll(".stat"), (stat) => [stat.querySelector(".stat-label")?.textContent, stat.querySelector(".stat-hint")?.textContent]);
    expect(stats.slice(0, 2)).toEqual([
      ["Sale w biurze", "dostępne do rezerwacji"],
      ["Łączna pojemność", "tyle osób mieszczą razem wszystkie sale"],
    ]);
    expect(stats[2][0]).toBe("Rezerwacje");
    expect(stats[2][1]).toMatch(/^potwierdzone, \d+ anulowane$/);
  });
});
