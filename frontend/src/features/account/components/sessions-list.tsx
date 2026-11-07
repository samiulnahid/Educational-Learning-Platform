"use client";

import { useState } from "react";
import { useFormatter, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, CircleCheckIcon, InfoIcon, LaptopIcon } from "lucide-react";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from "@/components/ui/alert-dialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { sessionsQueryKey, useMySessions } from "@/features/account/queries";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { apiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { type MySession, revokeMyOtherSessions, revokeMySession } from "@/services/me";

type Notice =
  | { kind: "ended" }
  | { kind: "alreadyEnded" }
  | { kind: "othersEnded"; count: number }
  | { kind: "error"; message: string };

/**
 * The signed-in user's sessions (S1.7d, `GET /api/v1/me/sessions`), fetched in the browser only.
 *
 * - The current session (the API's `isCurrent`) is marked "This device" and has no end button: the
 *   user logs out with the existing Log out action.
 * - Ending another session, or all others, needs a confirmation. A session that had already ended
 *   (`404 auth.session_not_found`: unknown, ended or not the user's, never distinguished) gives a
 *   notice, not an error, and the list is reloaded.
 * - IP addresses and user agents are user data: rendered as React text (escaped, never HTML) and
 *   marked `translate="no"`. The user agent is clipped, with its full value one click away.
 * - A `401` (the session ended meanwhile) leads to the login page (query client `onSessionEnded`).
 */
export function SessionsList() {
  const t = useTranslations("account.sessions");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const queryClient = useQueryClient();
  const sessions = useMySessions();
  const [notice, setNotice] = useState<Notice>();

  const reload = () => queryClient.invalidateQueries({ queryKey: sessionsQueryKey });
  const failed = (error: unknown) =>
    setNotice({
      kind: "error",
      message: authErrorMessage(
        error,
        (key) => tErrors(key),
        (key) => tApi(key),
      ),
    });

  const endOne = useMutation({
    mutationFn: (sessionId: string) => revokeMySession(apiClient, sessionId),
    onMutate: () => setNotice(undefined),
    onSuccess: () => setNotice({ kind: "ended" }),
    onError: (error) => {
      if (isApiError(error) && error.code === AUTH_ERROR_CODES.sessionNotFound) {
        setNotice({ kind: "alreadyEnded" });
      } else {
        failed(error);
      }
    },
    onSettled: reload,
  });

  const endOthers = useMutation({
    mutationFn: () => revokeMyOtherSessions(apiClient),
    onMutate: () => setNotice(undefined),
    onSuccess: (result) => setNotice({ kind: "othersEnded", count: result.revokedSessions }),
    onError: failed,
    onSettled: reload,
  });

  if (sessions.isPending) return <LoadingSkeleton variant="list" />;
  if (sessions.isError) {
    return (
      <ErrorState
        headingLevel="h3"
        title={t("loadErrorTitle")}
        message={authErrorMessage(
          sessions.error,
          (key) => tErrors(key),
          (key) => tApi(key),
        )}
        onRetry={() => void sessions.refetch()}
      />
    );
  }

  const others = sessions.data.filter((session) => !session.isCurrent);
  const busy = endOne.isPending || endOthers.isPending;

  return (
    <div className="grid gap-4">
      <SessionNotice notice={notice} />

      <ul aria-label={t("listLabel")} className="grid gap-3">
        {sessions.data.map((session) => (
          <li key={session.id}>
            <SessionItem
              session={session}
              busy={busy}
              ending={endOne.isPending && endOne.variables === session.id}
              onEnd={() => endOne.mutate(session.id)}
            />
          </li>
        ))}
      </ul>

      {others.length > 0 ? (
        <ConfirmButton
          label={endOthers.isPending ? t("endingOthers") : t("endOthers")}
          disabled={busy}
          title={t("endOthersConfirmTitle")}
          description={t("endOthersConfirmDescription")}
          confirm={t("endOthersConfirm")}
          cancel={t("cancel")}
          onConfirm={() => endOthers.mutate()}
          className="justify-self-start"
        />
      ) : (
        <p className="text-sm text-muted-foreground">{t("noOthers")}</p>
      )}
    </div>
  );
}

function SessionNotice({ notice }: { notice: Notice | undefined }) {
  const t = useTranslations("account.sessions");
  if (!notice) return null;
  if (notice.kind === "error") {
    return (
      <Alert variant="destructive" role="alert">
        <AlertCircleIcon aria-hidden="true" />
        <AlertTitle>{t("errorTitle")}</AlertTitle>
        <AlertDescription>{notice.message}</AlertDescription>
      </Alert>
    );
  }
  const text =
    notice.kind === "ended"
      ? t("ended")
      : notice.kind === "alreadyEnded"
        ? t("alreadyEnded")
        : t("othersEnded", { count: notice.count });
  return (
    <Alert variant={notice.kind === "alreadyEnded" ? "info" : "success"} role="status">
      {notice.kind === "alreadyEnded" ? (
        <InfoIcon aria-hidden="true" />
      ) : (
        <CircleCheckIcon aria-hidden="true" />
      )}
      <AlertDescription>{text}</AlertDescription>
    </Alert>
  );
}

function SessionItem({
  session,
  busy,
  ending,
  onEnd,
}: {
  session: MySession;
  busy: boolean;
  ending: boolean;
  onEnd: () => void;
}) {
  const t = useTranslations("account.sessions");
  const format = useFormatter();
  const [expanded, setExpanded] = useState(false);
  const when = (value: string) => {
    const date = new Date(value);
    return t("dateTime", {
      date: format.dateTime(date, "short"),
      time: format.dateTime(date, "time"),
    });
  };
  const userAgent = session.userAgent?.trim();

  return (
    <article
      className="grid gap-3 rounded-lg border bg-card p-4"
      aria-current={session.isCurrent ? "true" : undefined}
      data-testid="session-item"
    >
      <div className="flex min-w-0 items-start gap-3">
        <LaptopIcon className="mt-0.5 size-5 shrink-0 text-muted-foreground" aria-hidden="true" />
        <div className="grid min-w-0 flex-1 gap-1">
          <p className="sr-only">{t("device")}</p>
          {userAgent ? (
            <p
              translate="no"
              data-testid="session-user-agent"
              className={expanded ? "text-sm break-all" : "line-clamp-2 text-sm break-all"}
            >
              {userAgent}
            </p>
          ) : (
            <p className="text-sm text-muted-foreground">{t("unknownDevice")}</p>
          )}
          {userAgent && userAgent.length > 60 ? (
            <button
              type="button"
              className="justify-self-start text-xs font-medium text-primary hover:underline"
              aria-expanded={expanded}
              onClick={() => setExpanded((value) => !value)}
            >
              {expanded ? t("showLess") : t("showFull")}
            </button>
          ) : null}
        </div>
        {session.isCurrent ? <Badge variant="success">{t("thisDevice")}</Badge> : null}
      </div>

      <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
        <div className="grid gap-0.5">
          <dt className="text-muted-foreground">{t("ipAddress")}</dt>
          <dd translate="no" className="break-all">
            {session.ipAddress || t("unknownIp")}
          </dd>
        </div>
        <div className="grid gap-0.5">
          <dt className="text-muted-foreground">{t("signedIn")}</dt>
          <dd>{when(session.createdAt)}</dd>
        </div>
        <div className="grid gap-0.5">
          <dt className="text-muted-foreground">{t("lastSignInOrRefresh")}</dt>
          <dd>{when(session.lastSeenAt)}</dd>
        </div>
        <div className="grid gap-0.5">
          <dt className="text-muted-foreground">{t("expires")}</dt>
          <dd>{when(session.expiresAt)}</dd>
        </div>
      </dl>

      {session.isCurrent ? (
        <p className="text-sm text-muted-foreground">{t("currentHint")}</p>
      ) : (
        <ConfirmButton
          label={ending ? t("ending") : t("end")}
          disabled={busy}
          title={t("endConfirmTitle")}
          description={t("endConfirmDescription")}
          confirm={t("endConfirm")}
          cancel={t("cancel")}
          onConfirm={onEnd}
          className="justify-self-start"
        />
      )}
    </article>
  );
}

/** A button that asks for confirmation (AlertDialog: focus-trapped, Escape cancels). */
function ConfirmButton({
  label,
  disabled,
  title,
  description,
  confirm,
  cancel,
  onConfirm,
  className,
}: {
  label: string;
  disabled: boolean;
  title: string;
  description: string;
  confirm: string;
  cancel: string;
  onConfirm: () => void;
  className?: string;
}) {
  return (
    <AlertDialog>
      <AlertDialogTrigger asChild>
        <Button variant="outline" size="sm" disabled={disabled} className={className}>
          {label}
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{cancel}</AlertDialogCancel>
          <AlertDialogAction variant="destructive" onClick={onConfirm}>
            {confirm}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
