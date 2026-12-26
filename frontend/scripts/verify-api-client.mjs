import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const frontendRoot = path.resolve(__dirname, '..');
const srcRoot = path.join(frontendRoot, 'src');
const backendAuthSetup = path.resolve(frontendRoot, '..', 'backend', 'Override.Api', 'Auth', 'AuthSetup.cs');

function walkFiles(dir) {
  const results = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      results.push(...walkFiles(full));
    } else if (/\.(ts|tsx)$/.test(entry.name)) {
      results.push(full);
    }
  }
  return results;
}

const files = walkFiles(srcRoot);
const sharedApiPath = path.join(srcRoot, 'lib', 'api.ts');

// 1. Static guard: zero legacy X-Override-CSRF headers anywhere in frontend/src
const legacyHeaderHits = [];
// 2. Static guard: zero direct fetch() calls bypassing frontend/src/lib/api.ts
const directFetchHits = [];

for (const file of files) {
  const content = fs.readFileSync(file, 'utf8');
  const rel = path.relative(frontendRoot, file);
  const lines = content.split(/\r?\n/);

  lines.forEach((line, idx) => {
    if (/X-Override-CSRF/i.test(line)) {
      legacyHeaderHits.push(`${rel}:${idx + 1}: ${line.trim()}`);
    }
    if (file !== sharedApiPath && /\bfetch\s*\(/.test(line)) {
      directFetchHits.push(`${rel}:${idx + 1}: ${line.trim()}`);
    }
  });
}

assert.equal(
  legacyHeaderHits.length,
  0,
  `Found forbidden legacy CSRF header(s):\n${legacyHeaderHits.join('\n')}`,
);

assert.equal(
  directFetchHits.length,
  0,
  `Found direct fetch() call(s) bypassing src/lib/api.ts:\n${directFetchHits.join('\n')}`,
);

// 3. Parity guard: frontend CSRF constants match backend AuthConstants
const authCs = fs.readFileSync(backendAuthSetup, 'utf8');
const backendNameMatch = authCs.match(/CsrfHeaderName\s*=\s*"([^"]+)"/);
const backendValMatch = authCs.match(/CsrfHeaderValue\s*=\s*"([^"]+)"/);
assert.ok(backendNameMatch, 'Could not find CsrfHeaderName in AuthSetup.cs');
assert.ok(backendValMatch, 'Could not find CsrfHeaderValue in AuthSetup.cs');

const apiTs = fs.readFileSync(sharedApiPath, 'utf8');
const frontendNameMatch = apiTs.match(/CSRF_HEADER_NAME\s*=\s*'([^']+)'/);
const frontendValMatch = apiTs.match(/CSRF_HEADER_VALUE\s*=\s*'([^']+)'/);
assert.ok(frontendNameMatch, 'Could not find CSRF_HEADER_NAME in src/lib/api.ts');
assert.ok(frontendValMatch, 'Could not find CSRF_HEADER_VALUE in src/lib/api.ts');

assert.equal(
  frontendNameMatch[1],
  backendNameMatch[1],
  `CSRF header name mismatch: frontend='${frontendNameMatch[1]}' backend='${backendNameMatch[1]}'`,
);
assert.equal(
  frontendValMatch[1],
  backendValMatch[1],
  `CSRF header value mismatch: frontend='${frontendValMatch[1]}' backend='${backendValMatch[1]}'`,
);

// 4. Verify all 5 previously failing API modules import apiFetch from shared client
const featureModules = [
  'src/features/assessments/assessmentApi.ts',
  'src/features/assessments/promptApi.ts',
  'src/features/references/referenceApi.ts',
  'src/features/projects/projectApi.ts',
  'src/features/admin/userDataApi.ts',
];
for (const mod of featureModules) {
  const modContent = fs.readFileSync(path.join(frontendRoot, mod), 'utf8');
  assert.match(
    modContent,
    /import\s*\{[^}]*\bapiFetch\b[^}]*\}\s*from\s*'\.\.\/\.\.\/lib\/api'/,
    `${mod} must import apiFetch from ../../lib/api`,
  );
}

console.log(
  `PASS: API client security audit (${files.length} files scanned, 0 bypassed fetch calls, 0 legacy CSRF headers, backend/frontend header parity verified: ${frontendNameMatch[1]}=${frontendValMatch[1]}).`,
);
