import { ApiError } from "@rezerwo/api-client";
import { formatOfficeSlot, toOfficeDate } from "@rezerwo/date-utils";

const blockErrors: Record<string, string> = {
  booking_conflict: "W tym czasie sala ma potwierdzoną rezerwację.",
  block_conflict: "W tym czasie sala ma już inną blokadę.",
  invalid_time: "Koniec blokady musi być późniejszy niż jej początek i niż bieżąca chwila.",
  room_not_found: "Nie znaleziono sali.",
  forbidden: "Blokady zakłada i zdejmuje tylko administrator.",
};

export function blockErrorMessage(error: unknown, fallback: string): string {
  return (error instanceof ApiError && error.code && blockErrors[error.code]) || fallback;
}

export function formatBlockRange(startsAt: string, endsAt: string, officeTimeZone: string): string {
  if (toOfficeDate(startsAt, officeTimeZone) === toOfficeDate(endsAt, officeTimeZone)) return formatOfficeSlot(startsAt, endsAt, officeTimeZone);
  const slot = (value: string) => formatOfficeSlot(value, value, officeTimeZone).replace(/–.*$/, "");
  return `${slot(startsAt)} – ${slot(endsAt)}`;
}
