/**
 * Site-wide identity used for metadata, the header and the footer. The brand name is not
 * translated; all other site copy lives in the message catalogs (`common.site`).
 * The final brand name is not decided yet; change it here only.
 */
export const siteConfig = {
  name: "Educational Learning Platform",
  shortName: "Learning Platform",
  classRange: { from: 5, to: 12 },
} as const;
