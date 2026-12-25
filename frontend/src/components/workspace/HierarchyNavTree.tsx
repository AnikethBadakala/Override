import { BookOpen, CheckCircle2, ChevronDown, ChevronRight, ClipboardCheck, Folder, FolderOpen } from 'lucide-react';
import type { LessonHierarchyNode, LessonSection } from '../../types';
import { computeNodeProgress, DIRECT_CONCEPT_ID } from '../../lib/lessonHierarchy';

interface HierarchyNavTreeProps {
  directSections?: LessonSection[];
  chapters?: LessonHierarchyNode[];
  activeConceptId: string;
  activeSectionId: string;
  completedIds: Set<string>;
  /** Controls which chapter / container nodes are expanded to show child concepts. */
  expandedIds: Set<string>;
  /** Controls which concepts have their individual learning subsections expanded in the sidebar (collapsed by default). */
  expandedSectionListIds: Set<string>;
  onToggleNode: (nodeId: string) => void;
  onToggleSectionList: (conceptId: string) => void;
  onSelectConcept: (conceptId: string) => void;
  onSelectSection: (sectionId: string, conceptId: string) => void;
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
  activeConceptId,
  activeSectionId,
  completedIds,
  expandedIds,
  expandedSectionListIds,
  onToggleNode,
  onToggleSectionList,
  onSelectConcept,
  onSelectSection,
  onExpandAll,
  onCollapseAll,
  showAssessment = false,
  assessmentStepId = '__assessment__',
  assessmentPassed = false,
  readOnly = false,
}: HierarchyNavTreeProps) {
  const directDoneCount = directSections.filter((s) => completedIds.has(s.id)).length;
  const directAllDone = !readOnly && directSections.length > 0 && directDoneCount === directSections.length;
  const isDirectActive = activeConceptId === DIRECT_CONCEPT_ID;
  const isDirectSubsExpanded = expandedSectionListIds.has(DIRECT_CONCEPT_ID);

  return (
    <div className="hierarchy-nav-wrap">
      {chapters.length > 0 ? (
        <div className="hierarchy-nav-controls">
          <button
            type="button"
            className="hierarchy-control-btn"
            onClick={onExpandAll}
          >
            Expand chapters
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
        {directSections.length > 0 ? (
          <div className="hierarchy-node depth-0">
            <div className={`hierarchy-concept-row ${isDirectActive ? 'active' : ''} ${directAllDone ? 'done' : ''}`}>
              <button
                type="button"
                className="hierarchy-sub-toggle"
                onClick={() => onToggleSectionList(DIRECT_CONCEPT_ID)}
                aria-expanded={isDirectSubsExpanded}
                aria-label={`${isDirectSubsExpanded ? 'Collapse' : 'Expand'} Overview subsections`}
                title={isDirectSubsExpanded ? 'Hide subsections' : 'Show subsections'}
              >
                {isDirectSubsExpanded ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
              </button>
              <button
                type="button"
                className="hierarchy-concept-btn"
                onClick={() => onSelectConcept(DIRECT_CONCEPT_ID)}
                aria-current={isDirectActive ? 'page' : undefined}
              >
                <span className="hierarchy-folder-icon" aria-hidden="true">
                  {directAllDone ? (
                    <CheckCircle2 size={14} className="hierarchy-done-icon" />
                  ) : (
                    <BookOpen size={14} />
                  )}
                </span>
                <span className="hierarchy-node-title">Overview</span>
                {!readOnly ? (
                  <span className={`hierarchy-node-count ${directAllDone ? 'done' : ''}`}>
                    {directDoneCount}/{directSections.length}
                  </span>
                ) : null}
              </button>
            </div>

            {isDirectSubsExpanded ? (
              <div className="hierarchy-node-children hierarchy-subsection-list">
                {directSections.map((sec) => {
                  const isSecActive = activeSectionId === sec.id;
                  const isDone = !readOnly && completedIds.has(sec.id);
                  return (
                    <button
                      key={sec.id}
                      type="button"
                      className={`section-nav-item hierarchy-section-item ${isSecActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                      onClick={() => onSelectSection(sec.id, DIRECT_CONCEPT_ID)}
                      aria-current={isSecActive ? 'step' : undefined}
                    >
                      <span className="section-nav-index">
                        {isDone ? <CheckCircle2 size={12} /> : <span className="hierarchy-dot" aria-hidden="true" />}
                      </span>
                      <span className="section-nav-label">{sec.title}</span>
                    </button>
                  );
                })}
              </div>
            ) : null}
          </div>
        ) : null}

        {chapters.map((chapter) => (
          <HierarchyTreeNode
            key={chapter.id}
            node={chapter}
            depth={0}
            activeConceptId={activeConceptId}
            activeSectionId={activeSectionId}
            completedIds={completedIds}
            expandedIds={expandedIds}
            expandedSectionListIds={expandedSectionListIds}
            onToggleNode={onToggleNode}
            onToggleSectionList={onToggleSectionList}
            onSelectConcept={onSelectConcept}
            onSelectSection={onSelectSection}
            readOnly={readOnly}
          />
        ))}

        {showAssessment ? (
          <button
            type="button"
            className={`section-nav-item assessment-step ${
              activeConceptId === assessmentStepId ? 'active' : ''
            } ${assessmentPassed ? 'done' : ''}`}
            onClick={() => onSelectConcept(assessmentStepId)}
            aria-current={activeConceptId === assessmentStepId ? 'page' : undefined}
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
  activeConceptId: string;
  activeSectionId: string;
  completedIds: Set<string>;
  expandedIds: Set<string>;
  expandedSectionListIds: Set<string>;
  onToggleNode: (nodeId: string) => void;
  onToggleSectionList: (conceptId: string) => void;
  onSelectConcept: (conceptId: string) => void;
  onSelectSection: (sectionId: string, conceptId: string) => void;
  readOnly: boolean;
}

function HierarchyTreeNode({
  node,
  depth,
  activeConceptId,
  activeSectionId,
  completedIds,
  expandedIds,
  expandedSectionListIds,
  onToggleNode,
  onToggleSectionList,
  onSelectConcept,
  onSelectSection,
  readOnly,
}: HierarchyTreeNodeProps) {
  const hasSubtopics = (node.subtopics?.length ?? 0) > 0;
  const hasOwnSections = (node.sections?.length ?? 0) > 0;
  const isChapter = depth === 0;

  const progress = computeNodeProgress(node, completedIds);
  const isAllDone = !readOnly && progress.total > 0 && progress.completed === progress.total;
  const isActiveConcept = activeConceptId === node.id;

  const isContainerExpanded = expandedIds.has(node.id);
  const isSubsExpanded = expandedSectionListIds.has(node.id);

  // Leaf concept node (has own learning sections, no child subtopics)
  if (!hasSubtopics && hasOwnSections) {
    return (
      <div className={`hierarchy-node depth-${Math.min(depth, 3)}`}>
        <div
          className={`hierarchy-concept-row ${isChapter ? 'is-chapter-concept' : 'is-concept'} ${
            isActiveConcept ? 'active' : ''
          } ${isAllDone ? 'done' : ''}`}
        >
          <button
            type="button"
            className="hierarchy-sub-toggle"
            onClick={() => onToggleSectionList(node.id)}
            aria-expanded={isSubsExpanded}
            aria-label={`${isSubsExpanded ? 'Collapse' : 'Expand'} ${node.title} subsections`}
            title={isSubsExpanded ? 'Hide subsections' : `Show ${node.sections?.length ?? 0} subsections`}
          >
            {isSubsExpanded ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
          </button>
          <button
            type="button"
            className="hierarchy-concept-btn"
            onClick={() => onSelectConcept(node.id)}
            aria-current={isActiveConcept ? 'page' : undefined}
          >
            <span className="hierarchy-folder-icon" aria-hidden="true">
              {isAllDone ? (
                <CheckCircle2 size={14} className="hierarchy-done-icon" />
              ) : isChapter ? (
                <Folder size={14} />
              ) : (
                <BookOpen size={13} />
              )}
            </span>
            <span className="hierarchy-node-title">{node.title}</span>
            {!readOnly && progress.total > 0 ? (
              <span className={`hierarchy-node-count ${isAllDone ? 'done' : ''}`}>
                {progress.completed}/{progress.total}
              </span>
            ) : null}
          </button>
        </div>

        {isSubsExpanded ? (
          <div className="hierarchy-node-children hierarchy-subsection-list">
            {(node.sections ?? []).map((sec) => {
              const isSecActive = activeSectionId === sec.id;
              const isDone = !readOnly && completedIds.has(sec.id);
              return (
                <button
                  key={sec.id}
                  type="button"
                  className={`section-nav-item hierarchy-section-item ${isSecActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                  onClick={() => onSelectSection(sec.id, node.id)}
                  aria-current={isSecActive ? 'step' : undefined}
                >
                  <span className="section-nav-index">
                    {isDone ? <CheckCircle2 size={12} /> : <span className="hierarchy-dot" aria-hidden="true" />}
                  </span>
                  <span className="section-nav-label">{sec.title}</span>
                </button>
              );
            })}
          </div>
        ) : null}
      </div>
    );
  }

  // Container chapter / parent node (has child subtopics, and optionally own intro sections)
  return (
    <div className={`hierarchy-node depth-${Math.min(depth, 3)}`}>
      <div className={`hierarchy-container-row ${isChapter ? 'is-chapter' : 'is-subtopic'} ${isAllDone ? 'done' : ''}`}>
        <button
          type="button"
          className={`hierarchy-node-toggle ${isChapter ? 'is-chapter' : 'is-subtopic'} ${isAllDone ? 'done' : ''} ${
            isActiveConcept ? 'active-concept' : ''
          }`}
          onClick={() => onToggleNode(node.id)}
          aria-expanded={isContainerExpanded}
        >
          <span className="hierarchy-chevron" aria-hidden="true">
            {isContainerExpanded ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          </span>
          <span className="hierarchy-folder-icon" aria-hidden="true">
            {isAllDone ? (
              <CheckCircle2 size={14} className="hierarchy-done-icon" />
            ) : isContainerExpanded ? (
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

        {!readOnly && isChapter && progress.total > 0 ? (
          <div className="hierarchy-mini-progress" aria-hidden="true">
            <div
              className={`hierarchy-mini-progress-fill ${isAllDone ? 'done' : ''}`}
              style={{ width: `${progress.percent}%` }}
            />
          </div>
        ) : null}
      </div>

      {isContainerExpanded ? (
        <div className="hierarchy-node-children">
          {hasOwnSections ? (
            <div className="hierarchy-node">
              <div className={`hierarchy-concept-row is-concept ${isActiveConcept ? 'active' : ''}`}>
                <button
                  type="button"
                  className="hierarchy-sub-toggle"
                  onClick={() => onToggleSectionList(node.id)}
                  aria-expanded={isSubsExpanded}
                  aria-label={`${isSubsExpanded ? 'Collapse' : 'Expand'} ${node.title} overview subsections`}
                >
                  {isSubsExpanded ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
                </button>
                <button
                  type="button"
                  className="hierarchy-concept-btn"
                  onClick={() => onSelectConcept(node.id)}
                  aria-current={isActiveConcept ? 'page' : undefined}
                >
                  <span className="hierarchy-folder-icon" aria-hidden="true">
                    <BookOpen size={13} />
                  </span>
                  <span className="hierarchy-node-title">{node.title} (Overview)</span>
                </button>
              </div>
              {isSubsExpanded ? (
                <div className="hierarchy-node-children hierarchy-subsection-list">
                  {(node.sections ?? []).map((sec) => {
                    const isSecActive = activeSectionId === sec.id;
                    const isDone = !readOnly && completedIds.has(sec.id);
                    return (
                      <button
                        key={sec.id}
                        type="button"
                        className={`section-nav-item hierarchy-section-item ${isSecActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                        onClick={() => onSelectSection(sec.id, node.id)}
                        aria-current={isSecActive ? 'step' : undefined}
                      >
                        <span className="section-nav-index">
                          {isDone ? <CheckCircle2 size={12} /> : <span className="hierarchy-dot" aria-hidden="true" />}
                        </span>
                        <span className="section-nav-label">{sec.title}</span>
                      </button>
                    );
                  })}
                </div>
              ) : null}
            </div>
          ) : null}

          {(node.subtopics ?? []).map((sub) => (
            <HierarchyTreeNode
              key={sub.id}
              node={sub}
              depth={depth + 1}
              activeConceptId={activeConceptId}
              activeSectionId={activeSectionId}
              completedIds={completedIds}
              expandedIds={expandedIds}
              expandedSectionListIds={expandedSectionListIds}
              onToggleNode={onToggleNode}
              onToggleSectionList={onToggleSectionList}
              onSelectConcept={onSelectConcept}
              onSelectSection={onSelectSection}
              readOnly={readOnly}
            />
          ))}
        </div>
      ) : null}
    </div>
  );
}
