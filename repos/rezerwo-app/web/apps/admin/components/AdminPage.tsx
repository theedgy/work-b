"use client";

import React, { useEffect, useMemo, useState } from "react";
import { createRoomBlock, deleteRoomBlock, getBookings, getRoomBlocks, getRooms, sampleOffices, type Booking, type Room, type RoomBlock } from "@rezerwo/api-client";
import { formatBookingRange, formatOfficeSlot, officeTimeToUtc } from "@rezerwo/date-utils";
import { AppHeader, Badge, Button, Card, Field, Stat, Table } from "@rezerwo/ui";
import { nextBooking } from "./next-booking";
import { blockErrorMessage, formatBlockRange } from "./room-blocks";

const offices = ["Warszawa", "Lizbona"];

function officeTone(office: string) { return office === "Lizbona" ? "lis" : "waw"; }
function formatMoney(minor: number) { return `${(minor / 100).toLocaleString("pl-PL")} zł`; }
function officeTimeZone(office: string) { return sampleOffices.find((item) => item.name === office)?.timeZone ?? "Europe/Warsaw"; }

export default function AdminPage() {
  const [rooms, setRooms] = useState<Room[]>([]);
  const [bookings, setBookings] = useState<Booking[]>([]);
  const [office, setOffice] = useState(offices[0]);
  const [error, setError] = useState("");
  const [openedAt] = useState(() => new Date());
  const [blocks, setBlocks] = useState<RoomBlock[]>([]);
  const [blockError, setBlockError] = useState("");

  useEffect(() => {
    void Promise.all([getRooms(), getBookings()])
      .then(([nextRooms, nextBookings]) => { setRooms(nextRooms); setBookings(nextBookings); })
      .catch(() => setError("Nie udało się pobrać danych biura."));
  }, []);

  useEffect(() => {
    void getRoomBlocks(office).then(setBlocks).catch(() => setError("Nie udało się pobrać blokad sal."));
  }, [office]);

  async function submitBlock(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    const timeZone = officeTimeZone(office);
    setBlockError("");
    try {
      const block = await createRoomBlock({ roomId: String(data.get("roomId")), startsAt: officeTimeToUtc(String(data.get("startsAt")), timeZone), endsAt: officeTimeToUtc(String(data.get("endsAt")), timeZone), reason: String(data.get("reason")) });
      setBlocks((current) => [...current, block].sort((a, b) => Date.parse(a.startsAt) - Date.parse(b.startsAt)));
      form.reset();
    } catch (cause) {
      setBlockError(blockErrorMessage(cause, "Nie udało się zablokować sali."));
    }
  }

  async function removeBlock(id: string) {
    setBlockError("");
    try {
      await deleteRoomBlock(id);
      setBlocks((current) => current.filter((block) => block.id !== id));
    } catch (cause) {
      setBlockError(blockErrorMessage(cause, "Nie udało się zdjąć blokady."));
    }
  }

  const officeRooms = useMemo(() => rooms.filter((room) => room.office === office), [rooms, office]);
  const officeBookings = useMemo(() => bookings.filter((booking) => booking.office === office).sort((a, b) => a.startsAt.localeCompare(b.startsAt)), [bookings, office]);
  const capacity = officeRooms.reduce((sum, room) => sum + room.capacity, 0);
  const confirmed = officeBookings.filter((booking) => booking.status === "confirmed").length;

  return <>
    <AppHeader app="Office manager">
      <nav className="office-switch" aria-label="Biuro">
        {offices.map((name) => <button key={name} type="button" className={name === office ? "active" : ""} aria-pressed={name === office} onClick={() => setOffice(name)}>{name}</button>)}
      </nav>
    </AppHeader>
    <main>
      <section className="page-intro"><div><p className="eyebrow">Panel office managera</p><h1>Panel administracyjny</h1><p className="muted">Sale i rezerwacje biura {office === "Lizbona" ? "w Lizbonie" : "w Warszawie"}.</p></div></section>
      {error && <p className="alert" role="alert">{error}</p>}
      <div className="stats">
        <Stat label="Sale w biurze" value={officeRooms.length} hint="aktywne sale" />
        <Stat label="Łączna pojemność" value={capacity} hint="miejsc we wszystkich salach" />
        <Stat label="Rezerwacje" value={confirmed} hint={`potwierdzone, ${officeBookings.length - confirmed} anulowane`} />
      </div>
      <div className="grid">
        <Card title="Sale biura" subtitle={`${officeRooms.length} sal`}>
          <Table columns={["Sala", "Pojemność", "Stawka", "Wyposażenie", "Najbliższa rezerwacja"]} empty={officeRooms.length === 0 ? <p className="empty">Brak sal w tym biurze.</p> : undefined}>
            {officeRooms.map((room) => <tr key={room.id}>
              <td><span className="cell-room"><span className={`dot dot-${officeTone(room.office)}`} aria-hidden="true" />{room.name}</span>
                {blocks.filter((block) => block.roomId === room.id).map((block) => { const range = formatBlockRange(block.startsAt, block.endsAt, officeTimeZone(room.office)); return <span key={block.id} className="muted cell-sub">Blokada: {range} · {block.reason} <Button variant="ghost" onClick={() => void removeBlock(block.id)} aria-label={`Zdejmij blokadę ${room.name}, ${range}`}>Zdejmij</Button></span>; })}</td>
              <td>{room.capacity} os.</td>
              <td>{formatMoney(room.hourlyRateMinor)}/h</td>
              <td>{room.equipment?.length ? <span className="chips">{room.equipment.map((item) => <Badge key={item}>{item}</Badge>)}</span> : <span className="muted">brak</span>}</td>
              <td>{(() => { const next = nextBooking(bookings, room.id, openedAt); return next ? formatOfficeSlot(next.startsAt, next.endsAt, officeTimeZone(room.office)) : <span className="muted">brak</span>; })()}</td>
            </tr>)}
          </Table>
        </Card>
        <Card title="Rezerwacje biura" subtitle={`${officeBookings.length} łącznie`}>
          <Table columns={["Spotkanie", "Sala", "Termin", "Status"]} empty={officeBookings.length === 0 ? <p className="empty">Brak rezerwacji w tym biurze.</p> : undefined}>
            {officeBookings.map((booking) => <tr key={booking.id}>
              <td><strong className="cell-title">{booking.title}</strong><span className="muted cell-sub">{booking.attendees} os.</span></td>
              <td>{booking.roomName}</td>
              <td><span className="cell-title">{new Date(booking.startsAt).toLocaleDateString("pl-PL", { day: "numeric", month: "short" })}</span><span className="muted cell-sub">{formatBookingRange(booking.startsAt, booking.endsAt)}</span></td>
              <td><Badge tone={booking.status === "confirmed" ? "success" : "neutral"}>{booking.status === "confirmed" ? "Potwierdzona" : "Anulowana"}</Badge></td>
            </tr>)}
          </Table>
        </Card>
        <Card title="Zablokuj salę" subtitle={`Czas biura ${office === "Lizbona" ? "w Lizbonie" : "w Warszawie"}`}>
          <form className="block-form" onSubmit={(event) => void submitBlock(event)}>
            <Field label="Sala"><select name="roomId" required>{officeRooms.map((room) => <option key={room.id} value={room.id}>{room.name}</option>)}</select></Field>
            <Field label="Początek blokady"><input name="startsAt" type="datetime-local" required /></Field>
            <Field label="Koniec blokady"><input name="endsAt" type="datetime-local" required /></Field>
            <Field label="Powód"><input name="reason" required placeholder="Np. Przegląd projektora" /></Field>
            {blockError && <p className="alert" role="alert">{blockError}</p>}
            <Button type="submit">Zablokuj salę</Button>
          </form>
        </Card>
      </div>
    </main>
  </>;
}
