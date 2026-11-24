import './LeagueRank.css';

export function LeagueRank({ rank, change }: { rank: number | null; change: number | null }) {
  if (rank === null) return <>—</>;

  let label = 'No previous stage';
  let marker = '—';
  let direction = 'flat';
  if (change === 0) {
    label = 'Same position as the previous stage';
    marker = '0';
  } else if (change != null) {
    const places = Math.abs(change);
    const gained = change > 0;
    direction = gained ? 'up' : 'down';
    label = `${gained ? 'Up' : 'Down'} ${places} ${places === 1 ? 'place' : 'places'} since the previous stage`;
    marker = `${gained ? '↑' : '↓'}${places}`;
  }

  return (
    <>
      {rank}
      <span className={`league-rank-change ${direction}`} role="img" aria-label={label} title={label}>
        {marker}
      </span>
    </>
  );
}
