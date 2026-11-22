import classNames from 'classnames';
import React, { useMemo } from 'react';
import Link from 'Components/Link/Link';
import { useSingleSeries } from 'Series/useSeries';
import { getFormatLabel } from 'Utilities/Series/animeLabels';
import getSeriesPath from 'Utilities/Series/getSeriesPath';
import translate from 'Utilities/String/translate';
import { FranchiseEntry, FranchiseRelation } from './Franchise';
import getFranchiseGraph, {
  FRANCHISE_LANES,
  FranchiseGraphNode,
} from './getFranchiseGraph';
import styles from './FranchiseRelationGraph.module.css';

const LANE_LABEL_WIDTH = 150;
const NODE_WIDTH = 180;
const NODE_HEIGHT = 56;
const COLUMN_GAP = 40;
const LANE_HEIGHT = 110;

const LANE_TITLE_KEYS = {
  main: 'FranchiseLaneMain',
  side: 'FranchiseLaneSide',
  alternative: 'FranchiseLaneAlternative',
  movies: 'FranchiseLaneMovies',
} as const;

const getX = (node: FranchiseGraphNode) =>
  LANE_LABEL_WIDTH + node.column * (NODE_WIDTH + COLUMN_GAP);

const getY = (node: FranchiseGraphNode) =>
  FRANCHISE_LANES.indexOf(node.lane) * LANE_HEIGHT +
  (LANE_HEIGHT - NODE_HEIGHT) / 2;

function GraphNodeContent({ node }: { node: FranchiseGraphNode }) {
  const series = useSingleSeries(node.seriesId);

  return (
    <div
      className={classNames(styles.node, !node.inLibrary && styles.missing)}
      title={node.title}
    >
      {series ? (
        <Link className={styles.nodeTitle} to={getSeriesPath(series)}>
          {node.title}
        </Link>
      ) : (
        <span className={styles.nodeTitle}>{node.title}</span>
      )}

      <div className={styles.nodeMeta}>
        {node.format && node.format !== 'unknown' ? (
          <span>{getFormatLabel(node.format)}</span>
        ) : null}

        {node.inLibrary ? null : (
          <Link
            className={styles.addLink}
            to={`/add/new?term=${encodeURIComponent(`anidb:${node.aniDbId}`)}`}
          >
            {translate('Add')}
          </Link>
        )}
      </div>
    </div>
  );
}

interface FranchiseRelationGraphProps {
  entries: FranchiseEntry[];
  relations: FranchiseRelation[];
}

function FranchiseRelationGraph({
  entries,
  relations,
}: FranchiseRelationGraphProps) {
  const { nodes, edges } = useMemo(
    () => getFranchiseGraph(entries, relations),
    [entries, relations]
  );

  const nodeById = useMemo(
    () => new Map(nodes.map((node) => [node.aniDbId, node])),
    [nodes]
  );

  const width =
    LANE_LABEL_WIDTH + nodes.length * (NODE_WIDTH + COLUMN_GAP) - COLUMN_GAP;
  const height = FRANCHISE_LANES.length * LANE_HEIGHT;

  return (
    <div className={styles.container}>
      <svg
        className={styles.graph}
        width={width}
        height={height}
        viewBox={`0 0 ${width} ${height}`}
        role="img"
        aria-label={translate('FranchiseRelationGraph')}
      >
        <defs>
          <marker
            id="franchise-arrow"
            viewBox="0 0 10 10"
            refX="9"
            refY="5"
            markerWidth="7"
            markerHeight="7"
            orient="auto-start-reverse"
          >
            <path d="M 0 0 L 10 5 L 0 10 z" className={styles.arrow} />
          </marker>
        </defs>

        {FRANCHISE_LANES.map((lane, index) => (
          <g key={lane}>
            <rect
              className={styles.lane}
              x={0}
              y={index * LANE_HEIGHT}
              width={width}
              height={LANE_HEIGHT}
            />
            <text
              className={styles.laneLabel}
              x={12}
              y={index * LANE_HEIGHT + LANE_HEIGHT / 2}
            >
              {translate(LANE_TITLE_KEYS[lane])}
            </text>
          </g>
        ))}

        {edges.map((edge) => {
          const from = nodeById.get(edge.from);
          const to = nodeById.get(edge.to);

          if (!from || !to) {
            return null;
          }

          const forward = to.column >= from.column;
          const x1 = getX(from) + (forward ? NODE_WIDTH : 0);
          const y1 = getY(from) + NODE_HEIGHT / 2;
          const x2 = getX(to) + (forward ? 0 : NODE_WIDTH);
          const y2 = getY(to) + NODE_HEIGHT / 2;
          const midX = (x1 + x2) / 2;
          const midY = (y1 + y2) / 2 - (y1 === y2 ? 28 : 0);
          const isHard =
            edge.type === 'sequel' ||
            edge.type === 'prequel' ||
            edge.type === 'parentStory';

          return (
            <g key={`${edge.from}-${edge.to}`}>
              <path
                className={classNames(styles.edge, !isHard && styles.softEdge)}
                d={`M ${x1} ${y1} Q ${midX} ${midY} ${x2} ${y2}`}
                markerEnd="url(#franchise-arrow)"
                fill="none"
              />
              <text
                className={styles.edgeLabel}
                x={midX}
                y={(y1 + y2) / 2 - (y1 === y2 ? 14 : 4)}
                textAnchor="middle"
              >
                {translate(
                  `AnimeRelation${edge.type
                    .charAt(0)
                    .toUpperCase()}${edge.type.slice(1)}`
                )}
              </text>
            </g>
          );
        })}

        {nodes.map((node) => (
          <foreignObject
            key={node.aniDbId}
            x={getX(node)}
            y={getY(node)}
            width={NODE_WIDTH}
            height={NODE_HEIGHT}
          >
            <GraphNodeContent node={node} />
          </foreignObject>
        ))}
      </svg>
    </div>
  );
}

export default FranchiseRelationGraph;
