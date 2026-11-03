import { InfoIcon } from "lucide-react";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";

/**
 * Accounts are delivered by the authentication module. Until then the auth forms are rendered
 * disabled with this notice, rather than pretending to submit.
 */
export function AuthUnavailableNotice() {
  return (
    <Alert variant="info">
      <InfoIcon aria-hidden="true" />
      <AlertTitle>Accounts are not available yet</AlertTitle>
      <AlertDescription>
        Sign-in and registration are being prepared and will open soon.
      </AlertDescription>
    </Alert>
  );
}
