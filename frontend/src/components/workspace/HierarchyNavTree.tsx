import { CheckCircle2, ChevronDown, ChevronRight, ClipboardCheck, Folder, FolderOpen } from 'lucide-react';
import type { LessonHierarchyNode, LessonSection } from '../../types';
import { computeNodeProgress } from '../../lib/lessonHierarchy';

interface HierarchyNavTreeProps {
  directSections?: LessonSection[];
  chapters?: LessonHierarchyNode[];
  activeStepId: string;
  completedIds: Set<string>;
  expandedIds: Set<string>;
  onToggleNode: (nodeId: string) => void;
  onSelectSection: (sectionId: string) => void;
  onExpandAll: () => void;
  onCollapseAll: () => void;
  showAssessment?: boolean;
  assessmentStepId?: string;
  assessmentPassed?: boolean;
  readOnly?: boolean;
}

export function HierarchyNavTree({
  directSections = [],
  chapters = [],
  activeStepId,
  completedIds,
  expandedIds,
  onToggleNode,
  onSelectSection,
  onExpandAll,
  onCollapseAll,
  showAssessment = false,
  assessmentStepId = '__assessment__',
  assessmentPassed = false,
  readOnly = false,
}: HierarchyNavTreeProps) {
  return (
    <div className="hierarchy-nav-wrap">
      {chapters.length > 0 ? (
        <div className="hierarchy-nav-controls">
          <button
            type="button"
            className="hierarchy-control-btn"
            onClick={onExpandAll}
          >
            Expand all
          </button>
          <span className="hierarchy-control-sep" aria-hidden="true">·</span>
          <button
            type="button"
            className="hierarchy-control-btn"
            onClick={onCollapseAll}
          >
            Collapse all
          </button>
        </div>
      ) : null}

      <nav className="section-nav hierarchy-nav" aria-label="Hierarchical lesson navigation">
        {directSections.map((section, idx) => {
          const isActive = activeStepId === section.id;
          const isDone = !readOnly && completedIds.has(section.id);
          return (
            <button
              key={section.id}
              type="button"
              className={`section-nav-item ${isActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
              onClick={() => onSelectSection(section.id)}
              aria-current={isActive ? 'step' : undefined}
              title={section.title}
            >
              <span className="section-nav-index">
                {isDone ? <CheckCircle2 size={14} /> : idx + 1}
              </span>
              <span className="section-nav-label">{section.title}</span>
            </button>
          );
        })}

        {chapters.map((chapter) => (
          <HierarchyTreeNode
            key={chapter.id}
            node={chapter}
            depth={0}
            activeStepId={activeStepId}
            completedIds={completedIds}
            expandedIds={expandedIds}
            onToggleNode={onToggleNode}
            onSelectSection={onSelectSection}
            readOnly={readOnly}
          />
        ))}

        {showAssessment ? (
          <button
            type="button"
            className={`section-nav-item assessment-step ${
              activeStepId === assessmentStepId ? 'active' : ''
            } ${assessmentPassed ? 'done' : ''}`}
            onClick={() => onSelectSection(assessmentStepId)}
            aria-current={activeStepId === assessmentStepId ? 'step' : undefined}
          >
            <span className="section-nav-index">
              {assessmentPassed ? <CheckCircle2 size={14} /> : <ClipboardCheck size={14} />}
            </span>
            <span className="section-nav-label">Final Assessment</span>
          </button>
        ) : null}
      </nav>
    </div>
  );
}

interface HierarchyTreeNodeProps {
  node: LessonHierarchyNode;
  depth: number;
  activeStepId: string;
  completedIds: Set<string>;
  expandedIds: Set<string>;
  onToggleNode: (nodeId: string) => void;
  onSelectSection: (sectionId: string) => void;
  readOnly: boolean;
}

function HierarchyTreeNode({
  node,
  depth,
  activeStepId,
  completedIds,
  expandedIds,
  onToggleNode,
  onSelectSection,
  readOnly,
}: HierarchyTreeNodeProps) {
  const isExpanded = expandedIds.has(node.id);
  const progress = computeNodeProgress(node, completedIds);
  const isAllDone = !readOnly && progress.total > 0 && progress.completed === progress.total;
  const isChapter = depth === 0;

  return (
    <div className={`hierarchy-node depth-${Math.min(depth, 3)}`}>
      <button
        type="button"
        className={`hierarchy-node-toggle ${isChapter ? 'is-chapter' : 'is-subtopic'} ${isAllDone ? 'done' : ''}`}
        onClick={() => onToggleNode(node.id)}
        aria-expanded={isExpanded}
        title={node.title}
      >
        <span className="hierarchy-chevron" aria-hidden="true">
          {isExpanded ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
        </span>
        <span className="hierarchy-folder-icon" aria-hidden="true">
          {isAllDone ? (
            <CheckCircle2 size={14} className="hierarchy-done-icon" />
          ) : isExpanded ? (
            <FolderOpen size={14} />
          ) : (
            <Folder size={14} />
          )}
        </span>
        <span className="hierarchy-node-title">{node.title}</span>
        {!readOnly && progress.total > 0 ? (
          <span className={`hierarchy-node-count ${isAllDone ? 'done' : ''}`}>
            {progress.completed}/{progress.total}
          </span>
        ) : null}
      </button>

      {isExpanded ? (
        <div className="hierarchy-node-children">
          {(node.sections ?? []).map((sec) => {
            const isActive = activeStepId === sec.id;
            const isDone = !readOnly && completedIds.has(sec.id);
            return (
              <button
                key={sec.id}
                type="button"
                className={`section-nav-item hierarchy-section-item ${isActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                onClick={() => onSelectSection(sec.id)}
                aria-current={isActive ? 'step' : undefined}
                title={sec.title}
              >
                <span className="section-nav-index">
                  {isDone ? <CheckCircle2 size={13} /> : <span className="hierarchy-dot" aria-hidden="true" />}
                </span>
                <span className="section-nav-label">{sec.title}</span>
              </button>
            );
          })}

          {(node.subtopics ?? []).map((sub) => (
            <HierarchyTreeNode
              key={sub.id}
              node={sub}
              depth={depth + 1}
              activeStepId={activeStepId}
              completedIds={completedIds}
              expandedIds={expandedIds}
              onToggleNode={onToggleNode}
              onSelectSection={onSelectSection}
              readOnly={readOnly}
            />
          ))}
        </div>
      ) : null}
    </div>
  );
}
