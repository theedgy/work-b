import type { Booking } from "@rezerwo/api-client";

export function nextBooking(bookings: Booking[], roomId: string, now: Date): Booking | undefined {
  return bookings
    .filter((booking) => booking.roomId === roomId && booking.status === "confirmed" && Date.parse(booking.endsAt) > now.getTime())
    .reduce<Booking | undefined>((best, booking) => (!best || Date.parse(booking.startsAt) < Date.parse(best.startsAt) ? booking : best), undefined);
}
