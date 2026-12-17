import "@rezerwo/ui/src/theme.css";
import "./styles.css";
import type { Metadata } from "next";
import type { ReactNode } from "react";

export const metadata: Metadata = { title: "Panel managera · Rezerwo", description: "Sale i rezerwacje biura" };

export default function Layout({ children }: { children: ReactNode }) { return <html lang="pl"><body>{children}</body></html>; }
