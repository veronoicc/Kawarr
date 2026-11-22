import { AnimeFormat } from 'Series/Series';
import {
  AnimeRelationType,
  FranchiseEntry,
  FranchiseRelation,
} from './Franchise';

export type FranchiseLane = 'main' | 'side' | 'alternative' | 'movies';

export const FRANCHISE_LANES: FranchiseLane[] = [
  'main',
  'side',
  'alternative',
  'movies',
];

export interface FranchiseGraphNode {
  aniDbId: number;
  title: string;
  seriesId?: number;
  format?: AnimeFormat;
  inLibrary: boolean;
  lane: FranchiseLane;
  column: number;
}

export interface FranchiseGraphEdge {
  from: number;
  to: number;
  type: AnimeRelationType;
}

// Of two mirrored relations (sequel/prequel, side story/parent story, ...) only the forward one is drawn.
const FORWARD_PRIORITY: Partial<Record<AnimeRelationType, number>> = {
  sequel: 3,
  sideStory: 3,
  summary: 3,
  alternativeVersion: 3,
  prequel: 1,
  parentStory: 1,
  fullStory: 1,
};

const LANE_BY_RELATION: Partial<Record<AnimeRelationType, FranchiseLane>> = {
  sequel: 'main',
  prequel: 'main',
  parentStory: 'main',
  alternativeVersion: 'alternative',
};

const SIDE_FORMATS: AnimeFormat[] = ['ova', 'tvSpecial', 'musicVideo', 'other'];

function getEntryLane(
  entry: FranchiseEntry,
  alternativeIds: Set<number>
): FranchiseLane {
  if (entry.format === 'movie') {
    return 'movies';
  }

  if (alternativeIds.has(entry.aniDbId)) {
    return 'alternative';
  }

  return SIDE_FORMATS.includes(entry.format) ? 'side' : 'main';
}

// x = start-date order (relation targets outside the library sit right after the entry that links to them),
// lanes = main story / side stories & specials / alternative versions / movies.
export default function getFranchiseGraph(
  entries: FranchiseEntry[],
  relations: FranchiseRelation[]
) {
  const sorted = [...entries].sort(
    (a, b) =>
      (a.firstAired ?? '9999').localeCompare(b.firstAired ?? '9999') ||
      a.aniDbId - b.aniDbId
  );
  const position = new Map(
    sorted.map((entry, index) => [entry.aniDbId, index])
  );

  // Of two entries joined by an alternative-version relation the later one is the alternative.
  const alternativeIds = new Set<number>();

  relations
    .filter(
      (r) =>
        r.relationType === 'alternativeVersion' &&
        position.has(r.aniDbId) &&
        position.has(r.relatedAniDbId)
    )
    .forEach((r) => {
      alternativeIds.add(
        (position.get(r.aniDbId) ?? 0) > (position.get(r.relatedAniDbId) ?? 0)
          ? r.aniDbId
          : r.relatedAniDbId
      );
    });

  const nodes: FranchiseGraphNode[] = [];
  const added = new Set<number>();

  sorted.forEach((entry) => {
    added.add(entry.aniDbId);
    nodes.push({
      aniDbId: entry.aniDbId,
      title: entry.title,
      seriesId: entry.seriesId,
      format: entry.format,
      inLibrary: true,
      lane: getEntryLane(entry, alternativeIds),
      column: nodes.length,
    });

    relations
      .filter((r) => r.aniDbId === entry.aniDbId && !r.inLibrary)
      .forEach((r) => {
        if (added.has(r.relatedAniDbId)) {
          return;
        }

        added.add(r.relatedAniDbId);
        nodes.push({
          aniDbId: r.relatedAniDbId,
          title: r.relatedTitle ?? `AniDB ${r.relatedAniDbId}`,
          inLibrary: false,
          lane: LANE_BY_RELATION[r.relationType] ?? 'side',
          column: nodes.length,
        });
      });
  });

  const edgesByPair = new Map<string, FranchiseGraphEdge & { rank: number }>();

  relations
    .filter((r) => added.has(r.aniDbId) && added.has(r.relatedAniDbId))
    .forEach((r) => {
      const key = [r.aniDbId, r.relatedAniDbId].sort((a, b) => a - b).join('-');
      const rank = FORWARD_PRIORITY[r.relationType] ?? 2;
      const existing = edgesByPair.get(key);

      if (!existing || rank > existing.rank) {
        edgesByPair.set(key, {
          from: r.aniDbId,
          to: r.relatedAniDbId,
          type: r.relationType,
          rank,
        });
      }
    });

  return {
    nodes,
    edges: Array.from(edgesByPair.values()).map(({ from, to, type }) => ({
      from,
      to,
      type,
    })),
  };
}
