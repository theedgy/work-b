# Golden domain rules

1. Bookings for the same room do not overlap; adjacent time intervals are allowed.
2. A booking starts at least 30 minutes after it is created.
3. It lasts from 30 minutes to 8 hours and falls within the office's working hours of 08:00–20:00 in its time zone.
4. The cost is the hourly rate for each started half-hour, in grosz.
5. Cancellation at least 48 hours before the start refunds 100% of the booking cost, at least 24 hours before refunds 50%, later refunds nothing. The refund is rounded down to a full grosz; the cancellation fee is the cost minus the refund.
6. The organizer, the manager of the room's office or an administrator can edit or cancel a booking.
7. The number of attendees does not exceed the room's capacity.
8. Monthly billing totals confirmed bookings and late cancellation fees by cost center.
9. The organizer, the manager of the room's office and administrators can see details; everyone else sees only the occupied time intervals.
10. Weekly anonymization covers the email and display name of users inactive for more than 12 months.

Store timestamps in UTC (ISO 8601) in the database and API, and store amounts as integer grosz. Each SQL migration has a matching `.down.sql` file. Demo data is synthetic.
