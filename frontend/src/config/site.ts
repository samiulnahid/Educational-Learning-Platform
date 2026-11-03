/**
 * Site-wide identity used for metadata, the header and the footer.
 * The final brand name and copy are not decided yet; change them here only.
 */
export const siteConfig = {
  name: "Educational Learning Platform",
  shortName: "Learning Platform",
  description:
    "Structured video lessons, study notes, practice and revision for students from Class 5 to Class 12.",
  classRange: { from: 5, to: 12 },
} as const;
