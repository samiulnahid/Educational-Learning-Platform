import { notFound } from "next/navigation";

/**
 * Unknown paths below /{locale} render the localized not-found page with HTTP 404, the correct
 * `lang` and `noindex`. Known limitation (approved, F4.1): this route is rendered at request time
 * under Cache Components, so the visible 404 text appears after hydration (JavaScript required).
 */
export default function CatchAllNotFound() {
  notFound();
}
