import type { SelectionCandidate, SelectionReport, SelectionTeam } from './selectionApi';

/**
 * Plain-language explanation of a stored Cup selection. Pure and DOM-free:
 * everything here is display wording and display arithmetic over values the
 * backend already persisted; nothing is re-ranked or re-selected.
 */

export interface ComponentShare {
  key: 'bonus' | 'performance' | 'form' | 'chaos' | 'prestige';
  label: string;
  weightPermille: number;
  /** Athlete's standing on this component, 0..1000 within the compared field. */
  normThousandths: number;
  /** Rating points this component contributed (weight x standing). */
  contributionThousandths: number;
  /** The measured value behind the standing, formatted for display. */
  raw: string;
}

/** Display-only projection of fixed-point thousandths. */
export function formatRating(thousandths: number): string {
  return (thousandths / 1000).toFixed(3);
}

function percent(permille: number): string {
  return `${Math.round(permille / 10)}%`;
}

export function componentShares(report: SelectionReport, candidate: SelectionCandidate): ComponentShare[] {
  const share = (
    key: ComponentShare['key'],
    label: string,
    weightPermille: number,
    normThousandths: number,
    raw: string,
  ): ComponentShare => ({
    key,
    label,
    weightPermille,
    normThousandths,
    contributionThousandths: Math.floor((normThousandths * weightPermille) / 1000),
    raw,
  });
  return [
    share(
      'bonus',
      'Active bonus',
      report.bonusWeightPermille,
      candidate.bonusNormThousandths,
      `${formatRating(candidate.bonusRawThousandths)}% bonus`,
    ),
    share(
      'performance',
      'Season performance',
      report.performanceWeightPermille,
      candidate.performanceNormThousandths,
      `${formatRating(candidate.performanceRawThousandths)} championship pts`,
    ),
    share(
      'form',
      'Recent form',
      report.formWeightPermille,
      candidate.formNormThousandths,
      `${formatRating(candidate.formRaw)} weighted pts, last 10 stages`,
    ),
    share(
      'chaos',
      'Chaos form',
      report.chaosWeightPermille ?? 0,
      candidate.chaosNormThousandths ?? 0,
      `Chaos outcome ${candidate.chaosRaw ?? 0}`,
    ),
    share(
      'prestige',
      'Career prestige',
      report.prestigeWeightPermille,
      candidate.prestigeNormThousandths,
      `${candidate.prestigeRaw} prestige pts`,
    ),
  ];
}

/** "35% bonus + 30% season + 20% form + 5% chaos + 10% prestige" from the stored weights. */
export function formulaLabel(report: SelectionReport): string {
  const chaos = report.chaosWeightPermille ?? 0;
  const parts = [
    `${percent(report.bonusWeightPermille)} active bonus`,
    `${percent(report.performanceWeightPermille)} season performance`,
    `${percent(report.formWeightPermille)} recent form`,
  ];
  if (chaos > 0) {
    parts.push(`${percent(chaos)} chaos form`);
  }
  parts.push(`${percent(report.prestigeWeightPermille)} career prestige`);
  return parts.join(' + ');
}

export function selectedMembers(team: SelectionTeam): SelectionCandidate[] {
  return team.ranking
    .filter((candidate) => candidate.selected)
    .sort((a, b) => (a.selectionRank ?? 0) - (b.selectionRank ?? 0));
}

/** Reveal order builds suspense: the last squad number first, #1 last. */
export function revealOrder(team: SelectionTeam): SelectionCandidate[] {
  return selectedMembers(team).reverse();
}

/** The best-ranked athlete of this team's ranking who was not selected for it. */
export function firstOut(team: SelectionTeam): SelectionCandidate | null {
  return team.ranking.find((candidate) => !candidate.selected) ?? null;
}

const TIE_ORDER: { label: string; pick: (c: SelectionCandidate) => number }[] = [
  { label: 'active bonus', pick: (c) => c.bonusNormThousandths },
  { label: 'season performance', pick: (c) => c.performanceNormThousandths },
  { label: 'recent form', pick: (c) => c.formNormThousandths },
  { label: 'chaos form', pick: (c) => c.chaosNormThousandths ?? 0 },
  { label: 'career prestige', pick: (c) => c.prestigeNormThousandths },
];

/** What separated two athletes level on rating (the documented tie-break order). */
export function tieBreaker(winner: SelectionCandidate, loser: SelectionCandidate): string {
  const decided = TIE_ORDER.find((entry) => entry.pick(winner) !== entry.pick(loser));
  return decided ? decided.label : 'name order';
}

function strongest(shares: ComponentShare[]): ComponentShare {
  return shares.reduce((best, share) => (share.contributionThousandths > best.contributionThousandths ? share : best));
}

function strengthLine(report: SelectionReport, candidate: SelectionCandidate, field: string): string {
  const top = strongest(componentShares(report, candidate));
  const standing = top.normThousandths >= 1000 ? `the best ${top.label.toLowerCase()} of ${field}` : top.raw;
  return `Biggest factor: ${top.label.toLowerCase()} — ${formatRating(top.contributionThousandths)} of the ${formatRating(candidate.finalRatingThousandths)} rating (${standing}).`;
}

function colorLines(report: SelectionReport, team: SelectionTeam, candidate: SelectionCandidate): string[] {
  const field = report.hasFullRanking ? `all ${team.candidateCount} ${team.teamName} athletes` : `${team.teamName}`;
  const lines = [
    report.hasFullRanking
      ? `Ranked #${candidate.rank} of ${team.candidateCount} ${team.teamName} athletes; the top ${report.teamSize} make the squad.`
      : `Ranked #${candidate.rank} in ${team.teamName}; the top ${report.teamSize} make the squad.`,
    strengthLine(report, candidate, field),
  ];
  const out = firstOut(team);
  if (out) {
    const margin = candidate.finalRatingThousandths - out.finalRatingThousandths;
    lines.push(
      margin > 0
        ? `${formatRating(margin)} clear of the cut — first out is ${out.name} (#${out.rank}, ${formatRating(out.finalRatingThousandths)}).`
        : `Level on rating with ${out.name} (#${out.rank}); stayed ahead on ${tieBreaker(candidate, out)}.`,
    );
  }
  for (const extra of tierLines(candidate)) {
    lines.push(extra);
  }
  return lines;
}

function alternativeList(candidate: SelectionCandidate): string {
  return (candidate.alternatives ?? [])
    .map((alt) => `${alt.teamName} (#${alt.rank}${alt.fieldsTeam ? '' : ', no team this year'})`)
    .join(', ');
}

function reasonLine(team: SelectionTeam, candidate: SelectionCandidate): string | null {
  switch (candidate.reason) {
    case 'Capped':
      return `Capped: already played a Type Cup for ${team.teamName}, so it can never represent another type.`;
    case 'OnlyType':
      return `${team.teamName} is its only creature type with enough athletes to field a team.`;
    case 'BestRank':
      return `Could also represent ${alternativeList(candidate)}; plays for ${team.teamName}, where it ranks highest.`;
    case 'Balanced':
      return `Ranks higher for ${alternativeList(candidate)}, but plays for ${team.teamName} so that as many full teams as possible take part.`;
    default:
      return null;
  }
}

function typeLines(report: SelectionReport, team: SelectionTeam, candidate: SelectionCandidate): string[] {
  const lines = [
    report.hasFullRanking
      ? `Ranked #${candidate.rank} of ${team.candidateCount} eligible ${team.teamName} athletes.`
      : `Ranked #${candidate.rank} among ${team.teamName} athletes.`,
  ];
  const reason = reasonLine(team, candidate);
  if (reason) {
    lines.push(reason);
  }
  const ahead = team.ranking.filter((other) => !other.selected && other.rank < candidate.rank);
  if (ahead.length > 0) {
    const names = ahead
      .map((other) => `${other.name} (${other.assignedTeam ? `plays for ${other.assignedTeam}` : 'not placed'})`)
      .join(', ');
    lines.push(`Called up ahead of higher-ranked ${names}.`);
  }
  lines.push(strengthLine(report, candidate, 'all eligible athletes'));
  for (const extra of tierLines(candidate)) {
    lines.push(extra);
  }
  return lines;
}

/** Short tier name for the source-season league level (0 Superleague .. 3 Feeder 3, null Pool). */
export function tierLabel(level: number | null | undefined): string {
  switch (level) {
    case 0:
      return 'Superleague';
    case 1:
      return 'Feeder 1';
    case 2:
      return 'Feeder 2';
    case 3:
      return 'Feeder 3';
    default:
      return 'Pool';
  }
}

/** Compact league cell for ranking tables: league name plus tier (factor as title text). */
export function leagueCell(candidate: SelectionCandidate): { text: string; title: string } {
  const tier = tierLabel(candidate.sourceLeagueLevel ?? null);
  const league = candidate.sourceLeagueName ?? 'Pool';
  const factor = candidate.strengthFactorPermille;
  const title =
    factor === undefined
      ? `${league} · ${tier}`
      : `${league} · ${tier} · strength ×${(factor / 1000).toFixed(2)}`;
  return { text: tier === 'Pool' ? 'Pool' : `${league} · ${tier}`, title };
}

function hasTierContext(candidate: SelectionCandidate): boolean {
  return (
    candidate.sourceLeagueName !== undefined ||
    candidate.sourceLeagueLevel !== undefined ||
    candidate.strengthFactorPermille !== undefined ||
    candidate.unadjustedPerformanceThousandths !== undefined ||
    candidate.unadjustedFormAggregate !== undefined
  );
}

function hasPrestigeBreakdown(candidate: SelectionCandidate): boolean {
  return (
    candidate.prestigeSuperTitleRaw !== undefined ||
    candidate.prestigeFeeder1TitleRaw !== undefined ||
    candidate.prestigeFeeder2TitleRaw !== undefined ||
    candidate.prestigeFeeder3TitleRaw !== undefined ||
    candidate.prestigeAppearanceRaw !== undefined ||
    candidate.prestigeSuperStageRaw !== undefined ||
    candidate.prestigeFeeder1StageRaw !== undefined ||
    candidate.prestigeFeeder2StageRaw !== undefined ||
    candidate.prestigeFeeder3StageRaw !== undefined ||
    candidate.prestigeMajorCupRaw !== undefined ||
    candidate.prestigeCareerSuperleaguePoints !== undefined ||
    candidate.prestigeCareerFeeder1Points !== undefined ||
    candidate.prestigeCareerFeeder2Points !== undefined ||
    candidate.prestigeCareerFeeder3Points !== undefined ||
    candidate.prestigeCareerColorIndividualPoints !== undefined ||
    candidate.prestigeCareerColorTeamPoints !== undefined ||
    candidate.prestigeCareerTypeTeamPoints !== undefined
  );
}

function hasCareerBreakdown(candidate: SelectionCandidate): boolean {
  return (
    (candidate.prestigeCareerSuperleaguePoints ?? 0) > 0 ||
    (candidate.prestigeCareerFeeder1Points ?? 0) > 0 ||
    (candidate.prestigeCareerFeeder2Points ?? 0) > 0 ||
    (candidate.prestigeCareerFeeder3Points ?? 0) > 0 ||
    (candidate.prestigeCareerColorIndividualPoints ?? 0) > 0 ||
    (candidate.prestigeCareerColorTeamPoints ?? 0) > 0 ||
    (candidate.prestigeCareerTypeTeamPoints ?? 0) > 0
  );
}

function careerPrestigeSummary(candidate: SelectionCandidate): string {
  const parts: string[] = [];
  const push = (label: string, value: number | undefined): void => {
    if (value !== undefined && value > 0) {
      parts.push(`${label} ${value}`);
    }
  };
  push('Superleague', candidate.prestigeCareerSuperleaguePoints);
  push('F1', candidate.prestigeCareerFeeder1Points);
  push('F2', candidate.prestigeCareerFeeder2Points);
  push('F3', candidate.prestigeCareerFeeder3Points);
  push('Color individual', candidate.prestigeCareerColorIndividualPoints);
  push('Color team', candidate.prestigeCareerColorTeamPoints);
  push('Type team', candidate.prestigeCareerTypeTeamPoints);
  if (parts.length === 0) {
    return `Career prestige ${candidate.prestigeRaw} pts — no career placements yet.`;
  }
  return `Career prestige ${candidate.prestigeRaw} pts (${parts.join(', ')}).`;
}

function prestigeSummary(candidate: SelectionCandidate): string {
  // v4 reports (MSS-096) store real points in the career categories and zero
  // the legacy win-only fields; legacy v1-v3 reports do the opposite.
  if (hasCareerBreakdown(candidate)) {
    return careerPrestigeSummary(candidate);
  }
  const parts: string[] = [];
  const push = (label: string, value: number | undefined): void => {
    if (value !== undefined && value > 0) {
      parts.push(`${label} ${value}`);
    }
  };
  push('Super titles', candidate.prestigeSuperTitleRaw);
  push('F1 titles', candidate.prestigeFeeder1TitleRaw);
  push('F2 titles', candidate.prestigeFeeder2TitleRaw);
  push('F3 titles', candidate.prestigeFeeder3TitleRaw);
  push('Super appearances', candidate.prestigeAppearanceRaw);
  push('Super podiums', candidate.prestigeSuperStageRaw);
  push('F1 podiums', candidate.prestigeFeeder1StageRaw);
  push('F2 podiums', candidate.prestigeFeeder2StageRaw);
  push('F3 podiums', candidate.prestigeFeeder3StageRaw);
  push('major Cups', candidate.prestigeMajorCupRaw);
  if (parts.length === 0) {
    return `Career prestige ${candidate.prestigeRaw} pts — no titles, appearances or podiums yet.`;
  }
  return `Career prestige ${candidate.prestigeRaw} pts (${parts.join(', ')}).`;
}

/**
 * Tier context lines appended after the existing rank/strength/margin lines,
 * so reports without tier data read exactly as before. For shortlisted
 * candidates the report shows the source league/tier, the strength factor and
 * the unadjusted source-season inputs behind the adjusted rating parts, plus
 * a prestige summary. Pool athletes score zero season performance and form.
 */
export function tierLines(candidate: SelectionCandidate): string[] {
  if (!hasTierContext(candidate) && !hasPrestigeBreakdown(candidate)) {
    return [];
  }
  const lines: string[] = [];
  if (hasTierContext(candidate)) {
    const tier = tierLabel(candidate.sourceLeagueLevel ?? null);
    const league = candidate.sourceLeagueName ?? 'Pool';
    if (tier === 'Pool') {
      lines.push(
        `Source: common pool — no league season, so season performance and recent form score 0.000 regardless of older history.`,
      );
    } else {
      const factor = candidate.strengthFactorPermille ?? 0;
      const unadjustedPerf = candidate.unadjustedPerformanceThousandths ?? candidate.performanceRawThousandths;
      const unadjustedForm = candidate.unadjustedFormAggregate ?? candidate.formRaw;
      lines.push(
        `Source: ${league} (${tier}, strength ×${(factor / 1000).toFixed(2)}) — ` +
          `season ${formatRating(unadjustedPerf)} pts → ${formatRating(candidate.performanceRawThousandths)} adjusted, ` +
          `form ${formatRating(unadjustedForm)} → ${formatRating(candidate.formRaw)} adjusted.`,
      );
    }
  }
  if (hasPrestigeBreakdown(candidate)) {
    lines.push(prestigeSummary(candidate));
  }
  return lines;
}

/** Sentences explaining why a selected athlete is in this team. */
export function explainMember(report: SelectionReport, team: SelectionTeam, candidate: SelectionCandidate): string[] {
  return candidate.reason !== undefined || candidate.assignedTeam !== undefined
    ? typeLines(report, team, candidate)
    : colorLines(report, team, candidate);
}

/** Short status for a ranking row: squad number, or why the athlete is not in this team. */
export function outcomeLabel(team: SelectionTeam, candidate: SelectionCandidate): string {
  if (candidate.selected) {
    return `Selected #${candidate.selectionRank ?? candidate.rank}`;
  }
  if (candidate.assignedTeam) {
    return `Plays for ${candidate.assignedTeam}`;
  }
  if (candidate.assignedTeam === null) {
    return 'Not placed';
  }
  const cut = selectedMembers(team).at(-1);
  if (!cut) {
    return 'Not selected';
  }
  const gap = cut.finalRatingThousandths - candidate.finalRatingThousandths;
  return gap > 0 ? `${formatRating(gap)} short` : `Lost the tie on ${tieBreaker(cut, candidate)}`;
}

/** Reveal progress across the whole selection, e.g. 12 of 32 picks. */
export function revealTotals(report: SelectionReport, revealed: Record<string, number>): { shown: number; total: number } {
  let shown = 0;
  let total = 0;
  for (const team of report.teams) {
    const size = selectedMembers(team).length;
    total += size;
    shown += Math.min(revealed[team.teamKey] ?? 0, size);
  }
  return { shown, total };
}

/** The team whose next pick should be revealed: the active one, else the next unfinished team. */
export function nextRevealTeam(
  report: SelectionReport,
  revealed: Record<string, number>,
  activeKey: string | null,
): SelectionTeam | null {
  const unfinished = (team: SelectionTeam) => (revealed[team.teamKey] ?? 0) < selectedMembers(team).length;
  const active = report.teams.find((team) => team.teamKey === activeKey);
  if (active && unfinished(active)) {
    return active;
  }
  const start = active ? report.teams.indexOf(active) + 1 : 0;
  const ordered = [...report.teams.slice(start), ...report.teams.slice(0, start)];
  return ordered.find(unfinished) ?? null;
}
