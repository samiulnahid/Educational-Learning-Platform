import { InfoIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";

/**
 * Accounts are delivered by the authentication module. Until then the auth forms are rendered
 * disabled with this notice, rather than pretending to submit.
 */
export function AuthUnavailableNotice() {
  const t = useTranslations("auth.shared");
  return (
    <Alert variant="info">
      <InfoIcon aria-hidden="true" />
      <AlertTitle>{t("unavailableTitle")}</AlertTitle>
      <AlertDescription>{t("unavailableDescription")}</AlertDescription>
    </Alert>
  );
}
