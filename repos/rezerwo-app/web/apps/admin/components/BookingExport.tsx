"use client";

import React, { useState } from "react";
import { exportOfficeBookings } from "@rezerwo/api-client";
import { todayIso } from "@rezerwo/date-utils";
import { Button, Card, Field } from "@rezerwo/ui";

export function BookingExport({ office }: { office: string }) {
  const [from, setFrom] = useState(todayIso);
  const [to, setTo] = useState(todayIso);
  const [error, setError] = useState("");

  async function download() {
    setError("");
    try {
      const { fileName, content } = await exportOfficeBookings(office, from, to);
      const url = URL.createObjectURL(content);
      const link = document.createElement("a");
      link.href = url;
      link.download = fileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch {
      setError("Nie udało się pobrać pliku CSV z rezerwacjami.");
    }
  }

  return <Card title="Eksport rezerwacji" subtitle="Potwierdzone rezerwacje biura jako plik CSV">
    <Field label="Od"><input aria-label="Dzień początkowy" type="date" value={from} onChange={(event) => setFrom(event.target.value)} /></Field>
    <Field label="Do"><input aria-label="Dzień końcowy" type="date" value={to} onChange={(event) => setTo(event.target.value)} /></Field>
    <Button onClick={() => void download()}>Pobierz CSV</Button>
    {error && <p className="alert" role="alert">{error}</p>}
  </Card>;
}
