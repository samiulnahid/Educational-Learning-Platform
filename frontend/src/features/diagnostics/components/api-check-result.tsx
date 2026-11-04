import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import type { HealthReport, HealthState, SystemInfo } from "@/services/system";

const stateVariant: Record<HealthState, "success" | "warning" | "destructive"> = {
  Healthy: "success",
  Degraded: "warning",
  Unhealthy: "destructive",
};

export function HealthStateBadge({ state }: { state: HealthState }) {
  const t = useTranslations("dev.health.result.states");
  return <Badge variant={stateVariant[state]}>{t(state)}</Badge>;
}

type ApiCheckResultProps = {
  info: SystemInfo;
  health: HealthReport;
};

/** Shows the result of one API round trip. Renders in Server and Client Components alike. */
export function ApiCheckResult({ info, health }: ApiCheckResultProps) {
  const t = useTranslations("dev.health.result");
  return (
    <div className="space-y-4">
      <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-[auto_1fr]">
        <dt className="text-muted-foreground">{t("service")}</dt>
        <dd translate="no" className="font-medium">
          {info.name}
        </dd>
        <dt className="text-muted-foreground">{t("version")}</dt>
        <dd translate="no" className="font-mono text-xs break-all">
          {info.version}
        </dd>
        <dt className="text-muted-foreground">{t("serverTime")}</dt>
        <dd translate="no" className="font-mono text-xs">
          {info.serverTimeUtc}
        </dd>
        <dt className="text-muted-foreground">{t("dependencies")}</dt>
        <dd>
          <HealthStateBadge state={health.status} />
        </dd>
      </dl>
      <ul className="divide-y rounded-lg border text-sm" aria-label={t("checksLabel")}>
        {health.checks.map((check) => (
          <li key={check.name} className="flex items-center justify-between gap-4 px-3 py-2">
            <span translate="no" className="font-medium">
              {check.name}
            </span>
            <span className="flex items-center gap-3">
              <span className="text-xs text-muted-foreground tabular-nums">
                {t("duration", { ms: check.durationMs })}
              </span>
              <HealthStateBadge state={check.status} />
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}
