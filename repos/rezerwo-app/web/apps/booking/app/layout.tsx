import "@rezerwo/ui/src/theme.css";
import "./styles.css";
import type { Metadata } from "next";
import type { ReactNode } from "react";

export const metadata: Metadata = { title: "Rezerwacja sal · Rezerwo", description: "Rezerwacja sal w biurach w Warszawie i Lizbonie" };

export default function Layout({ children }: { children: ReactNode }) { return <html lang="pl"><body>{children}</body></html>; }
