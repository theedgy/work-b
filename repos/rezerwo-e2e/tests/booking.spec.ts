import { test, expect } from "@playwright/test";

test("booking page smoke test", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Zarezerwuj salę" })).toBeVisible();
});

test("completes the mock booking journey", async ({ page }) => {
  await page.goto("/");

  await page.getByLabel("Biuro").selectOption({ label: "Lizbona" });
  await expect(page.getByRole("heading", { name: "Tejo", level: 3 })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Wisła", level: 3 })).not.toBeVisible();

  await page.getByRole("button", { name: "Wybierz Tejo" }).click();
  await expect(page.getByRole("heading", { name: "Rezerwacja: Tejo" })).toBeVisible();
  await page.getByLabel("Tytuł spotkania").fill("Przegląd budżetu");
  await page.getByLabel("Liczba uczestników").fill("5");
  await page.getByLabel("Początek").fill("10:00");
  await page.getByLabel("Koniec").fill("11:00");
  await page.getByRole("button", { name: "Zarezerwuj" }).click();

  await expect(page.getByRole("status")).toHaveText("Sala jest zarezerwowana.");
  await expect(page.getByRole("heading", { name: "Moje rezerwacje" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Przegląd budżetu" })).toBeVisible();
});
