"use client";

import React, { useEffect, useMemo, useState } from "react";
import { acceptWaitlistOffer, ApiError, apiMode, createBooking, getAvailability, getBookings, getRooms, getWaitlist, joinWaitlist, leaveWaitlist, sampleBookings, sampleRooms, type Availability, type Booking, type BookingInput, type Room, type WaitlistEntry } from "@rezerwo/api-client";
import { formatBookingRange, formatBookingTime, formatDate, todayIso } from "@rezerwo/date-utils";
import { AppHeader, Badge, Button, Card, Field } from "@rezerwo/ui";

const dayStart = 8 * 60;
const dayEnd = 20 * 60;
const hourMarks = [8, 10, 12, 14, 16, 18, 20];

function officeTone(office: string) { return office === "Lizbona" ? "lis" : "waw"; }
function formatRate(minor: number) { return `${(minor / 100).toLocaleString("pl-PL")} zł/h`; }
function toClock(value: string) { return /^\d{2}:\d{2}$/.test(value) ? value : formatBookingTime(value); }
function toMinutes(clock: string) { const [h, m] = clock.split(":").map(Number); return h * 60 + m; }

function OfficeBadge({ office }: { office: string }) {
  return <span className={`badge badge-${officeTone(office)}`}>{office}</span>;
}

function DayTimeline({ busy }: { busy: { from: string; to: string }[] }) {
  const span = dayEnd - dayStart;
  return <div className="timeline" aria-label="Zajętość sali w ciągu dnia">
    <div className="timeline-track">
      {busy.map((slot) => {
        const from = Math.max(toMinutes(slot.from), dayStart);
        const to = Math.min(toMinutes(slot.to), dayEnd);
        if (Number.isNaN(from) || Number.isNaN(to) || to <= from) return null;
        return <span key={`${slot.from}-${slot.to}`} className="timeline-busy" style={{ left: `${((from - dayStart) / span) * 100}%`, width: `${((to - from) / span) * 100}%` }} title={`${slot.from}–${slot.to}`} />;
      })}
    </div>
    <div className="timeline-scale" aria-hidden="true">{hourMarks.map((hour) => <span key={hour} style={{ left: `${((hour * 60 - dayStart) / span) * 100}%` }}>{hour}:00</span>)}</div>
  </div>;
}

export default function BookingPage() {
  const [office, setOffice] = useState("");
  const [selected, setSelected] = useState<Room | null>(null);
  const [availableRooms, setAvailableRooms] = useState<Room[]>(apiMode === "api" ? [] : sampleRooms);
  const [date, setDate] = useState(todayIso());
  const [busy, setBusy] = useState<Availability[]>([]);
  const [bookings, setBookings] = useState<Booking[]>(apiMode === "api" ? [] : sampleBookings);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [hydrated, setHydrated] = useState(false);
  const [waitlist, setWaitlist] = useState<WaitlistEntry[]>([]);
  const [pendingWaitlist, setPendingWaitlist] = useState<(BookingInput & { date: string }) | null>(null);

  useEffect(() => setHydrated(true), []);

  useEffect(() => {
    void getRooms().then(setAvailableRooms).catch(() => setError("Nie udało się pobrać listy sal."));
    void getBookings(true).then(setBookings).catch(() => setError("Nie udało się pobrać Twoich rezerwacji."));
    void getWaitlist().then(setWaitlist).catch(() => setError("Nie udało się pobrać listy oczekujących."));
  }, []);

  const rooms = useMemo(() => availableRooms.filter((room) => !office || room.office === office), [availableRooms, office]);
  const slots = useMemo(() => busy.map((slot) => ({ from: toClock(slot.startsAt), to: toClock(slot.endsAt) })).sort((a, b) => a.from.localeCompare(b.from)), [busy]);
  const [showPast, setShowPast] = useState(false);
  const sorted = useMemo(() => [...bookings].sort((a, b) => a.startsAt.localeCompare(b.startsAt)), [bookings]);
  const startOfToday = hydrated ? new Date(new Date().setHours(0, 0, 0, 0)).getTime() : 0;
  const upcoming = sorted.filter((booking) => new Date(booking.endsAt).getTime() >= startOfToday);
  const past = sorted.filter((booking) => new Date(booking.endsAt).getTime() < startOfToday).reverse();

  async function loadAvailability(room: Room, day: string) {
    try { setBusy(await getAvailability(room.id, day)); } catch { setBusy([]); setError("Nie udało się pobrać zajętości sali."); }
  }

  async function chooseRoom(room: Room) {
    setSelected(room);
    setPendingWaitlist(null);
    setMessage("");
    setError("");
    await loadAvailability(room, date);
  }

  function changeDate(next: string) {
    setDate(next);
    if (selected) void loadAvailability(selected, next);
  }

  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selected) return;
    const form = event.currentTarget;
    const data = new FormData(form);
    const title = String(data.get("title"));
    const startsAt = String(data.get("startsAt"));
    const endsAt = String(data.get("endsAt"));
    const attendees = Number(data.get("attendees"));
    setError("");
    setMessage("");
    setPendingWaitlist(null);
    try {
      const result = await createBooking({ roomId: selected.id, date, startsAt, endsAt, title, attendees });
      const created: Booking = { id: result.id, roomId: selected.id, roomName: selected.name, office: selected.office, startsAt: new Date(`${date}T${startsAt}:00`).toISOString(), endsAt: new Date(`${date}T${endsAt}:00`).toISOString(), title, attendees, status: "confirmed" };
      setBookings((current) => [created, ...current]);
      setBusy((current) => [...current, { startsAt, endsAt }]);
      setMessage("Rezerwacja została utworzona.");
      form.reset();
    } catch (reason) {
      if (reason instanceof ApiError && reason.code === "booking_conflict") setPendingWaitlist({ roomId: selected.id, date, startsAt, endsAt, title, attendees });
      else setError("Nie udało się utworzyć rezerwacji. Sprawdź termin i spróbuj ponownie.");
    }
  }

  async function join() {
    if (!pendingWaitlist) return;
    setError("");
    try {
      const entry = await joinWaitlist(pendingWaitlist);
      setWaitlist((current) => [...current, entry].sort((a, b) => a.startsAt.localeCompare(b.startsAt)));
      setPendingWaitlist(null);
      setMessage(`Zapisano na listę oczekujących. Twoje miejsce w kolejce: ${entry.position}.`);
    } catch {
      setError("Nie udało się zapisać na listę oczekujących.");
    }
  }

  async function accept(entry: WaitlistEntry) {
    setError("");
    try {
      const result = await acceptWaitlistOffer(entry.id);
      setBookings((current) => [{ id: result.id, roomId: entry.roomId, roomName: entry.roomName, office: entry.office, startsAt: entry.startsAt, endsAt: entry.endsAt, title: entry.title, attendees: entry.attendees, status: "confirmed" }, ...current]);
      setWaitlist((current) => current.filter((item) => item.id !== entry.id));
    } catch {
      setError("Nie udało się przyjąć oferty.");
      void getWaitlist().then(setWaitlist).catch(() => undefined);
    }
  }

  async function leave(entry: WaitlistEntry) {
    setError("");
    try {
      await leaveWaitlist(entry.id);
      setWaitlist((current) => current.filter((item) => item.id !== entry.id));
    } catch {
      setError("Nie udało się zrezygnować z zapisu.");
    }
  }

  return <>
    <AppHeader app="Pracownik"><div className="header-meta"><span>Warszawa · Lizbona</span><span className="avatar" aria-hidden="true">JK</span></div></AppHeader>
    <main>
      <section className="page-intro">
        <div><p className="eyebrow">Sale konferencyjne</p><h1>Rezerwacja sali</h1><p className="muted">Znajdź miejsce na spotkanie w Warszawie lub Lizbonie.</p></div>
        <div className="date-picker"><Field label="Data"><input aria-label="Data rezerwacji" type="date" value={date} onChange={(event) => changeDate(event.target.value)} /></Field></div>
      </section>

      {error && <p className="alert" role="alert">{error}</p>}

      <div className="layout">
        <Card title="Dostępne sale" subtitle={`${rooms.length} z ${availableRooms.length} sal · ${formatDate(date)}`}>
          <div className="filters">
            <Field label="Biuro"><select aria-label="Biuro" value={office} onChange={(event) => setOffice(event.target.value)}><option value="">Wszystkie</option><option>Warszawa</option><option>Lizbona</option></select></Field>
          </div>
          <div className="rooms">
            {rooms.map((room) => <article className={`room${selected?.id === room.id ? " room-selected" : ""}`} key={room.id}>
              <span className={`room-icon room-icon-${officeTone(room.office)}`} aria-hidden="true">{room.name.slice(0, 1)}</span>
              <div className="room-body">
                <h3>{room.name}</h3>
                <div className="room-meta"><OfficeBadge office={room.office} /><span>do {room.capacity} osób</span><span>·</span><span>{formatRate(room.hourlyRateMinor)}</span></div>
                <div className="tags">{"Wyposażenie: " + room.equipment?.join(", ")}</div>
              </div>
              <Button variant={selected?.id === room.id ? "primary" : "secondary"} onClick={() => void chooseRoom(room)} aria-label={`Wybierz ${room.name}`}>{selected?.id === room.id ? "Wybrana" : "Wybierz"}</Button>
            </article>)}
            {rooms.length === 0 && <p className="empty">Brak sal spełniających wybrane kryteria.</p>}
          </div>
        </Card>

        <Card className="booking-panel" title={selected ? `Rezerwacja: ${selected.name}` : "Wybierz salę"} subtitle={selected ? `${selected.office} · do ${selected.capacity} osób · ${formatDate(date)}` : undefined}>
          {selected ? <form className="booking-form" onSubmit={(event) => void submit(event)}>
            <div className="availability">
              <div className="availability-head"><strong>Zajętość w tym dniu</strong><span className="muted">{slots.length === 0 ? "sala wolna" : `${slots.length} ${slots.length === 1 ? "rezerwacja" : "rezerwacje"}`}</span></div>
              <DayTimeline busy={slots} />
              {slots.length > 0 && <div className="slots">{slots.map((slot) => <span className="slot" key={`${slot.from}-${slot.to}`}>{slot.from}–{slot.to}</span>)}</div>}
            </div>
            <Field label="Tytuł spotkania"><input name="title" required placeholder="Np. Planowanie sprintu" /></Field>
            <Field label="Uczestnicy"><input name="attendees" type="number" min="1" max={selected.capacity} defaultValue="2" required /></Field>
            <div className="form-row">
              <Field label="Początek"><input name="startsAt" type="time" min="08:00" max="19:30" step="1800" required /></Field>
              <Field label="Koniec"><input name="endsAt" type="time" min="08:30" max="20:00" step="1800" required /></Field>
            </div>
            <p className="form-note muted">Sala jest dostępna w godzinach 8:00–20:00 czasu lokalnego biura.</p>
            <Button type="submit" className="btn-block">Zarezerwuj</Button>
            {pendingWaitlist && <div className="waitlist-offer"><p>Ten termin jest zajęty. Możesz zapisać się na listę oczekujących z wpisanymi danymi.</p><Button variant="secondary" className="btn-block" onClick={() => void join()}>Zapisz się na listę oczekujących</Button></div>}
            {message && <p className="message" role="status">{message}</p>}
          </form> : <div className="placeholder"><span className="placeholder-icon" aria-hidden="true">◷</span><p className="muted">Wybierz salę z listy, aby zobaczyć dostępność i zarezerwować termin.</p></div>}
        </Card>
      </div>

      <Card title="Lista oczekujących" subtitle={`Zapisy: ${waitlist.length}`}>
        {waitlist.length > 0 ? <div className="bookings">{waitlist.map((entry) => {
          const start = new Date(entry.startsAt);
          return <article className="booking" key={entry.id}>
            <div className="booking-date" aria-hidden="true"><strong>{hydrated ? start.getDate() : "·"}</strong><span>{hydrated ? start.toLocaleDateString("pl-PL", { month: "short" }) : ""}</span></div>
            <div className="booking-body"><h3>{entry.title}</h3><p className="muted">{hydrated ? `${formatBookingRange(entry.startsAt, entry.endsAt)} · ` : ""}{entry.roomName} · {entry.attendees} os.</p>
              <p>{entry.status === "offered" ? `Sala jest wolna. Oferta ważna do ${hydrated && entry.offerExpiresAt ? formatBookingTime(entry.offerExpiresAt) : ""}.` : `Miejsce w kolejce: ${entry.position}`}</p></div>
            <div className="booking-badges">{entry.status === "offered" ? <><Button onClick={() => void accept(entry)}>Przyjmij</Button><Button variant="secondary" onClick={() => void leave(entry)}>Odrzuć</Button></> : <Button variant="ghost" onClick={() => void leave(entry)}>Zrezygnuj</Button>}</div>
          </article>;
        })}</div> : <p className="empty">Nie czekasz na żaden termin.</p>}
      </Card>

      <Card title="Moje rezerwacje" subtitle={`Nadchodzące: ${upcoming.filter((booking) => booking.status === "confirmed").length}`} actions={past.length > 0 ? <Button variant="ghost" onClick={() => setShowPast((value) => !value)}>{showPast ? "Ukryj minione" : `Pokaż minione (${past.length})`}</Button> : undefined}>
        {upcoming.length + (showPast ? past.length : 0) > 0 ? <div className="bookings">{[...upcoming, ...(showPast ? past : [])].map((booking) => {
          const start = new Date(booking.startsAt);
          return <article className={`booking${past.includes(booking) ? " booking-past" : ""}`} key={booking.id}>
            <div className="booking-date" aria-hidden="true"><strong>{hydrated ? start.getDate() : "·"}</strong><span>{hydrated ? start.toLocaleDateString("pl-PL", { month: "short" }) : ""}</span></div>
            <div className="booking-body"><h3>{booking.title}</h3><p className="muted">{hydrated ? `${formatBookingRange(booking.startsAt, booking.endsAt)} · ` : ""}{booking.roomName} · {booking.attendees} os.</p></div>
            <div className="booking-badges"><OfficeBadge office={booking.office} />
            <Badge tone={booking.status === "confirmed" ? "success" : "neutral"}>{booking.status === "confirmed" ? "Potwierdzona" : "Anulowana"}</Badge></div>
          </article>;
        })}</div> : <p className="empty">Nie masz nadchodzących rezerwacji.</p>}
      </Card>
    </main>
  </>;
}
