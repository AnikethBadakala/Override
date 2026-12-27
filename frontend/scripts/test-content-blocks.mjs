import assert from 'node:assert/strict';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import React from 'react';
import { renderToStaticMarkup } from 'react-dom/server';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rootDir = path.resolve(__dirname, '..');

async function main() {
  const server = await createServer({
    root: rootDir,
    logLevel: 'error',
    server: { middlewareMode: true },
    appType: 'custom',
  });

  try {
    const mod = await server.ssrLoadModule('/src/components/ContentBlockRenderer.tsx');
    const { ContentBlockRenderer } = mod;

    const renderBlock = (block, highlightQuery) =>
      renderToStaticMarkup(
        React.createElement(ContentBlockRenderer, { block, highlightQuery }),
      );

    const cases = [
      {
        name: 'markdown prose, table, and GFM checklist',
        block: {
          id: 'b-md',
          type: 'markdown',
          text: [
            '**Hello** world',
            '',
            '| Col A | Col B |',
            '| --- | --- |',
            '| Val 1 | Val 2 |',
            '',
            '- [ ] Task one',
            '- [x] Task two',
          ].join('\n'),
        },
        assertFn: (html) => {
          assert.match(html, /<strong>Hello<\/strong>/);
          assert.match(html, /<table>/);
          assert.match(html, /Val 1/);
          assert.match(html, /type="checkbox"/);
        },
      },
      {
        name: 'code block V3.0 with filename and omitted optional fields',
        block: {
          id: 'b-code',
          type: 'code',
          language: 'markdown',
          filename: 'SKILL.md',
          code: '---\nname: database-audit\n---',
        },
        assertFn: (html) => {
          assert.match(html, /code-lang[^>]*>markdown</);
          assert.match(html, /code-filename[^>]*>SKILL\.md</);
          assert.match(html, /database-audit/);
        },
      },
      {
        name: 'mermaid block V3.0 with caption',
        block: {
          id: 'b-mermaid',
          type: 'mermaid',
          diagram: 'flowchart LR\n  A --> B',
          caption: 'Architecture flow',
        },
        assertFn: (html) => {
          assert.doesNotMatch(html, /Unsupported content block type/);
        },
      },
      {
        name: 'callout tip tone',
        block: {
          id: 'b-callout-tip',
          type: 'callout',
          tone: 'tip',
          title: 'Keep Context Lean',
          text: 'Put bulky **reference docs** in separate files.',
        },
        assertFn: (html) => {
          assert.match(html, /callout-card callout-tip/);
          assert.match(html, /Keep Context Lean/);
          assert.match(html, /<strong>reference docs<\/strong>/);
        },
      },
      {
        name: 'callout warning and danger tones',
        block: {
          id: 'b-callout-warn',
          type: 'callout',
          tone: 'warning',
          title: 'Watch Out',
          text: 'Edge case warning.',
        },
        assertFn: (html) => {
          assert.match(html, /callout-card callout-warning/);
          assert.match(html, /Watch Out/);
        },
      },
      {
        name: 'callout danger tone',
        block: {
          id: 'b-callout-danger',
          type: 'callout',
          tone: 'danger',
          title: 'Danger Zone',
          text: 'Do not drop production tables.',
        },
        assertFn: (html) => {
          assert.match(html, /callout-card callout-danger/);
          assert.match(html, /Danger Zone/);
        },
      },
      {
        name: 'note legacy alias block',
        block: {
          id: 'b-note',
          type: 'note',
          title: 'Note Title',
          content: 'Legacy content field.',
        },
        assertFn: (html) => {
          assert.match(html, /callout-card callout-info/);
          assert.match(html, /Note Title/);
          assert.match(html, /Legacy content field\./);
        },
      },
      {
        name: 'callout semantic interview question prefix renders interactive InterviewCard',
        block: {
          id: 'b-callout-interview',
          type: 'callout',
          tone: 'info',
          title: 'Interview Question: Why use progressive disclosure?',
          text: 'To avoid overloading context.',
        },
        assertFn: (html) => {
          assert.match(html, /interview-card/);
          assert.match(html, /Why use progressive disclosure\?/);
          assert.match(html, /Reveal answer/);
        },
      },
      {
        name: 'callout semantic flashcard prefix renders interactive Flashcard',
        block: {
          id: 'b-callout-flashcard',
          type: 'callout',
          tone: 'info',
          title: 'Flashcard: Skill Discovery',
          text: 'Metadata is indexed first.',
        },
        assertFn: (html) => {
          assert.match(html, /class="flashcard /);
          assert.match(html, /Skill Discovery/);
          assert.match(html, /Click to flip/);
        },
      },
      {
        name: 'callout semantic practical exercise prefix renders Exercise badge',
        block: {
          id: 'b-callout-exercise',
          type: 'callout',
          tone: 'tip',
          title: 'Practical Exercise: Write a SKILL.md',
          text: 'Create a minimal skill file.',
        },
        assertFn: (html) => {
          assert.match(html, /callout-card callout-tip/);
          assert.match(html, /Write a SKILL\.md/);
          assert.match(html, /Exercise/);
        },
      },
      {
        name: 'checklist legacy JSON block',
        block: {
          id: 'b-checklist',
          type: 'checklist',
          title: 'Skill Quality Checklist',
          items: ['Clear trigger', 'No hard-coded secrets'],
        },
        assertFn: (html) => {
          assert.match(html, /checklist-card/);
          assert.match(html, /Skill Quality Checklist/);
          assert.match(html, /Clear trigger/);
          assert.match(html, /type="checkbox"/);
        },
      },
      {
        name: 'table legacy JSON block',
        block: {
          id: 'b-table',
          type: 'table',
          headers: ['Name', 'Role'],
          rows: [['Alice', 'Maintainer']],
        },
        assertFn: (html) => {
          assert.match(html, /data-table/);
          assert.match(html, /<th>Name<\/th>/);
          assert.match(html, /<td>Alice<\/td>/);
        },
      },
      {
        name: 'exercise structured block with missing optional fields',
        block: {
          id: 'b-exercise',
          type: 'exercise',
          scenario: 'Build a health endpoint.',
        },
        assertFn: (html) => {
          assert.match(html, /exercise-card/);
          assert.match(html, /Build a health endpoint\./);
        },
      },
      {
        name: 'interview structured block',
        block: {
          id: 'b-interview',
          type: 'interview',
          question: 'What is idempotency?',
          answer: 'Repeating the request produces the same state.',
        },
        assertFn: (html) => {
          assert.match(html, /interview-card/);
          assert.match(html, /What is idempotency\?/);
        },
      },
      {
        name: 'flashcard structured block',
        block: {
          id: 'b-flashcard',
          type: 'flashcard',
          front: 'CAP Theorem',
          back: 'Consistency, Availability, Partition Tolerance',
        },
        assertFn: (html) => {
          assert.match(html, /class="flashcard /);
          assert.match(html, /CAP Theorem/);
        },
      },
      {
        name: 'inlineQuiz block from KnowledgeMarkdownParser',
        block: {
          id: 'b-inline-quiz',
          type: 'inlineQuiz',
          question: {
            id: 'q-1',
            question: 'When should full skill instructions be loaded?',
            options: ['Every turn', 'Only when task matches', 'After two failures'],
            correctIndex: 1,
            explanation: 'Progressive disclosure keeps context lean.',
          },
        },
        assertFn: (html) => {
          assert.match(html, /inline-mcq-card/);
          assert.match(html, /When should full skill instructions be loaded\?/);
          assert.match(html, /Only when task matches/);
          assert.match(html, /Check answer/);
          assert.doesNotMatch(html, /Unsupported content block type/);
        },
      },
      {
        name: 'mcq legacy block',
        block: {
          id: 'b-mcq',
          type: 'mcq',
          question: {
            id: 'q-2',
            question: 'Pick A',
            options: ['A', 'B'],
            correctIndex: 0,
            explanation: 'A is correct.',
          },
        },
        assertFn: (html) => {
          assert.match(html, /inline-mcq-card/);
          assert.match(html, /Pick A/);
        },
      },
      {
        name: 'pdf reference block',
        block: {
          id: 'b-pdf',
          type: 'pdf',
          assetKey: 'sample.pdf',
          title: 'Reference PDF',
        },
        assertFn: (html) => {
          assert.match(html, /pdf-ref-card/);
          assert.match(html, /Reference PDF/);
        },
      },
      {
        name: 'truly unknown block still renders safe alert',
        block: {
          id: 'b-unknown',
          type: 'future-block-v99',
        },
        assertFn: (html) => {
          assert.match(html, /Unsupported content block type/);
          assert.match(html, /future-block-v99/);
        },
      },
    ];

    for (const testCase of cases) {
      const html = renderBlock(testCase.block);
      testCase.assertFn(html);
      if (testCase.block.type !== 'future-block-v99') {
        assert.doesNotMatch(
          html,
          /Unsupported content block type/,
          `${testCase.name} unexpectedly rendered unsupported fallback`,
        );
      }
      console.log(`PASS: ${testCase.name}`);
    }

    console.log(`\nAll ${cases.length} content block regression tests passed.`);
  } finally {
    await server.close();
  }
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
