import React from "react";
import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import * as api from "@rezerwo/api-client";
import AdminPage from "../components/AdminPage";

vi.mock("@rezerwo/api-client", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@rezerwo/api-client")>();
  return { ...actual, getRooms: vi.fn(actual.getRooms) };
});

describe("admin load errors", () => {
  it("tells the office manager to refresh when office data fails to load", async () => {
    vi.mocked(api.getRooms).mockRejectedValueOnce(new Error("offline"));
    render(<AdminPage />);
    expect(await screen.findByRole("alert")).toHaveTextContent(/^Nie udało się pobrać danych biura\. Odśwież stronę\.$/);
  });
});
