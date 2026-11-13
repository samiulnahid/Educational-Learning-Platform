"use client";

import { useMemo } from "react";
import qrcode from "qrcode-generator";

import { QR_SAFE_VALUE } from "@/lib/auth/constants";

/**
 * A QR code drawn in the browser (S2.5): `qrcode-generator` computes the module matrix locally and React draws it as
 * one SVG path. The value (an `otpauth://` URI with the TOTP secret) never leaves the page: no image service, no
 * network request, no `innerHTML`, no data URL. Black on white with a 4-module quiet zone in both themes, so every
 * authenticator app can read it. Error correction `M`. A value that is not printable ASCII (a future contract change)
 * is never encoded: the localized `unavailableLabel` is shown instead, never the value.
 */
export function QrCode({
  value,
  label,
  unavailableLabel,
  size = 208,
}: {
  value: string;
  label: string;
  unavailableLabel: string;
  size?: number;
}) {
  const matrix = useMemo(() => {
    if (!QR_SAFE_VALUE.test(value)) return null;
    const qr = qrcode(0, "M");
    qr.addData(value, "Byte");
    qr.make();
    const count = qr.getModuleCount();
    const margin = 4;
    let d = "";
    for (let row = 0; row < count; row++) {
      for (let column = 0; column < count; column++) {
        if (qr.isDark(row, column)) d += `M${column + margin} ${row + margin}h1v1h-1z`;
      }
    }
    return { path: d, extent: count + margin * 2 };
  }, [value]);

  if (!matrix) {
    return (
      <p role="alert" className="text-sm text-destructive" data-testid="two-factor-qr-unavailable">
        {unavailableLabel}
      </p>
    );
  }
  const { path, extent } = matrix;
  return (
    <svg
      role="img"
      aria-label={label}
      width={size}
      height={size}
      viewBox={`0 0 ${extent} ${extent}`}
      shapeRendering="crispEdges"
      className="rounded-md border bg-white"
      data-testid="two-factor-qr"
    >
      <rect width={extent} height={extent} fill="#ffffff" />
      <path d={path} fill="#000000" />
    </svg>
  );
}
