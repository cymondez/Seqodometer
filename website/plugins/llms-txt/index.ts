import * as fs from 'node:fs/promises';
import * as path from 'node:path';
import type {LoadContext, Plugin} from '@docusaurus/types';
import sidebars from '../../sidebars';

interface DocSection {
  title: string;
  docIds: string[];
}

interface ProcessedDoc {
  id: string;
  title: string;
  summary: string;
  htmlPath: string;
  llmsPath: string;
  markdown: string;
}

interface GeneratedArtifacts {
  llmsTxt: string;
  llmsFullTxt: string;
  docs: ProcessedDoc[];
}

function collectSidebarSections(items: unknown): DocSection[] {
  const sections: DocSection[] = [];
  const rootIds: string[] = [];

  if (!Array.isArray(items)) {
    return sections;
  }

  for (const item of items) {
    if (typeof item === 'string') {
      rootIds.push(item);
      continue;
    }

    if (item && typeof item === 'object') {
      const record = item as {type?: string; label?: string; id?: string; items?: unknown[]};
      if (record.type === 'doc' && typeof record.id === 'string') {
        rootIds.push(record.id);
      } else if (record.type === 'category' && typeof record.label === 'string' && Array.isArray(record.items)) {
        if (rootIds.length > 0 && sections.length === 0) {
          sections.push({title: '概覽', docIds: [...rootIds]});
          rootIds.length = 0;
        }
        sections.push({
          title: record.label,
          docIds: flattenDocIds(record.items),
        });
      }
    }
  }

  if (rootIds.length > 0) {
    sections.unshift({title: '概覽', docIds: rootIds});
  }

  return sections;
}

function flattenDocIds(items: unknown[]): string[] {
  const ids: string[] = [];
  for (const item of items) {
    if (typeof item === 'string') {
      ids.push(item);
    } else if (item && typeof item === 'object') {
      const record = item as {type?: string; id?: string; items?: unknown[]};
      if (record.type === 'doc' && typeof record.id === 'string') {
        ids.push(record.id);
      } else if (Array.isArray(record.items)) {
        ids.push(...flattenDocIds(record.items));
      }
    }
  }
  return ids;
}

function parseFrontmatter(raw: string): {title?: string; slug?: string; body: string} {
  const normalized = raw.replace(/\r\n/g, '\n');
  if (!normalized.startsWith('---\n')) {
    return {body: normalized};
  }

  const endIdx = normalized.indexOf('\n---\n', 4);
  if (endIdx < 0) {
    return {body: normalized};
  }

  const fmBlock = normalized.slice(4, endIdx);
  const body = normalized.slice(endIdx + 5);
  let title: string | undefined;
  let slug: string | undefined;

  for (const line of fmBlock.split('\n')) {
    const colon = line.indexOf(':');
    if (colon <= 0) {
      continue;
    }
    const key = line.slice(0, colon).trim();
    const val = line.slice(colon + 1).trim().replace(/^['"]|['"]$/g, '');
    if (key === 'title') {
      title = val;
    } else if (key === 'slug') {
      slug = val;
    }
  }

  return {title, slug, body};
}

function normalizeBaseUrl(baseUrl: string): string {
  const trimmed = baseUrl.trim();
  if (!trimmed || trimmed === '/') {
    return '/';
  }
  const withLeading = trimmed.startsWith('/') ? trimmed : `/${trimmed}`;
  return withLeading.endsWith('/') ? withLeading : `${withLeading}/`;
}

function normalizeProseSegment(segment: string, docId: string, baseUrl: string): string {
  const docDir = path.posix.dirname(docId);
  const lines = segment.split('\n');
  const out: string[] = [];
  let inAdmonition = false;

  for (const line of lines) {
    if (/^\s*import\s+.+\s+from\s+['"]@theme\/.+['"];?\s*$/.test(line)) {
      continue;
    }

    if (/^\s*<\/?Tabs\s*>\s*$/.test(line) || /^\s*<\/TabItem>\s*$/.test(line)) {
      continue;
    }

    const tabMatch = line.match(/^\s*<TabItem\b[^>]*\blabel=["']([^"']+)["'][^>]*>\s*$/);
    if (tabMatch) {
      out.push(`### ${tabMatch[1]}`);
      out.push('');
      continue;
    }

    if (!inAdmonition) {
      const admMatch = line.match(/^:::(tip|info|warning|danger|note|caution)(?:\s+(.*))?$/);
      if (admMatch) {
        inAdmonition = true;
        const label = admMatch[2]?.trim() || admMatch[1].toUpperCase();
        out.push(`> **${label}**`);
        continue;
      }
    } else {
      if (line.trim() === ':::') {
        inAdmonition = false;
        out.push('');
        continue;
      }
      out.push(line.length === 0 ? '>' : `> ${line}`);
      continue;
    }

    const rewritten = line.replace(/\[([^\]]+)\]\(([^)]+)\)/g, (full, text: string, target: string) => {
      if (/^(https?:|mailto:|pathname:|\/)/i.test(target)) {
        return full;
      }
      const hashIdx = target.indexOf('#');
      const relPart = hashIdx >= 0 ? target.slice(0, hashIdx) : target;
      const hashPart = hashIdx >= 0 ? target.slice(hashIdx) : '';
      if (!relPart.endsWith('.md')) {
        return full;
      }
      const resolved = path.posix.normalize(docDir === '.' ? relPart : path.posix.join(docDir, relPart));
      const cleanId = resolved.replace(/\.md$/, '').replace(/^\.\//, '');
      return `[${text}](${baseUrl}llms/${cleanId}.md${hashPart})`;
    });

    out.push(rewritten);
  }

  return out.join('\n');
}

function normalizeMarkdownBody(body: string, docId: string, baseUrl: string): string {
  // Split around fenced code blocks so code examples remain byte-for-byte untouched
  const lines = body.split('\n');
  const chunks: Array<{isCode: boolean; content: string[]}> = [];
  let current: string[] = [];
  let inCode = false;

  for (const line of lines) {
    if (line.trimStart().startsWith('```')) {
      if (!inCode) {
        if (current.length > 0) {
          chunks.push({isCode: false, content: current});
          current = [];
        }
        inCode = true;
        current.push(line);
      } else {
        current.push(line);
        chunks.push({isCode: true, content: current});
        current = [];
        inCode = false;
      }
    } else {
      current.push(line);
    }
  }

  if (current.length > 0) {
    chunks.push({isCode: inCode, content: current});
  }

  const normalized = chunks
    .map(c => (c.isCode ? c.content.join('\n') : normalizeProseSegment(c.content.join('\n'), docId, baseUrl)))
    .join('\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim();

  return normalized;
}

function extractSummary(markdown: string, fallbackTitle: string): string {
  for (const rawLine of markdown.split('\n')) {
    const line = rawLine.trim();
    if (!line) {
      continue;
    }
    if (
      line.startsWith('#') ||
      line.startsWith('>') ||
      line.startsWith('```') ||
      line.startsWith('|') ||
      line.startsWith('-') ||
      line.startsWith('*') ||
      line.startsWith('<') ||
      /^\d+\./.test(line)
    ) {
      continue;
    }
    const clean = line.replace(/\*\*([^*]+)\*\*/g, '$1');
    return clean.length > 160 ? `${clean.slice(0, 157)}...` : clean;
  }
  return fallbackTitle;
}

async function generateArtifacts(siteDir: string, rawBaseUrl: string): Promise<GeneratedArtifacts> {
  const baseUrl = normalizeBaseUrl(rawBaseUrl);
  const version = (await fs.readFile(path.resolve(siteDir, '../VERSION'), 'utf8')).trim();
  const docsDir = path.join(siteDir, 'docs');
  const sections = collectSidebarSections((sidebars as {docsSidebar: unknown}).docsSidebar);
  const processedMap = new Map<string, ProcessedDoc>();

  for (const section of sections) {
    for (const docId of section.docIds) {
      const filePath = path.join(docsDir, `${docId}.md`);
      const raw = await fs.readFile(filePath, 'utf8');
      const {title, slug, body} = parseFrontmatter(raw);
      const resolvedTitle = title ?? docId;
      const normalizedBody = normalizeMarkdownBody(body, docId, baseUrl);
      const fullMarkdown = `# ${resolvedTitle}\n\n${normalizedBody}\n`;
      const htmlPath = slug === '/' ? `${baseUrl}docs/` : `${baseUrl}docs/${docId}`;
      const llmsPath = `${baseUrl}llms/${docId}.md`;

      processedMap.set(docId, {
        id: docId,
        title: resolvedTitle,
        summary: extractSummary(normalizedBody, resolvedTitle),
        htmlPath,
        llmsPath,
        markdown: fullMarkdown,
      });
    }
  }

  const llmsLines: string[] = [
    '# Seqodometer',
    '',
    `> High-concurrency, stateless mixed-radix odometer dispenser and sequence code generator for \`.NET 10\` (\`net10.0\`), engineered with zero storage, ORM, or DI container lock-in. Version: \`v${version}\`.`,
    '',
    '## Key Architectural Invariants for AI Agents',
    '',
    '- Target framework is `.NET 10` (`net10.0`) only.',
    '- Four NuGet packages with strict downward dependencies:',
    '  - `Seqodometer.Abstractions` — narrow behavioral ports (`ISequenceCounterRepository`, `ISerialDefinitionRepository`, `ISerialDefinitionSource`, `IDistributedLock`, `ISerialClock`, `ISerialScopeAccessor`, `ISerialMessageFormatter`, `IContextValueSource`) and domain records (`SerialDefinition`, `SerialSegment`, `SerialJson`), zero third-party packages.',
    '  - `Seqodometer` — stateless mixed-radix engine (`SerialTemplate`, `SequenceTemplate`, `SerialDefinitionValidator`), 4-tier `S -> G -> C -> D` whole-tree resolver, ref-counted `LocalDistributedLock`, bounded `CachingSerialDefinitionRepository`, and pure C# `SeqodometerRuntime.Create(...)`.',
    '  - `Seqodometer.Extensions.DependencyInjection` — composable `AddSeqodometer(...)`, concrete-forwarding `UseClock<T>` / `UseScopeAccessor<T>` / `UseDistributedLock<T>`, type-safe `IConfiguration` C-tier parser, and `IServiceScopeFactory`-backed lock validation (compatible with `Scoped` distributed locks).',
    '  - `Seqodometer.EntityFrameworkCore` — `ChangeTracker`-isolated relational storage (`ExecuteUpdateAsync`, `ExecuteDeleteAsync`, parameterized `INSERT`, never calling shared `DbContext.SaveChangesAsync()`), portable non-filtered unique indexes (`scope_key`, `period_key`), Savepoint lazy insert, narrow unique-constraint retry, and outer transaction rollback reclamation.',
    '- Dual numbering tracks: `ISerialDispenser` (UI/config-editable mixed-radix odometer via `ISerialDispenserFactory`) and `ISequenceCodeGenerator` (code-declared `{yyyy}-{seq:N}` templates).',
    '- Dispenser names are restricted to ASCII `[A-Za-z0-9._-]+` (max 64 chars); adjacent custom disks are checked with exact BFS (`dispenser.disks.ambiguous`) to forbid ambiguous serial encodings.',
    '- Non-natively-atomic counter increments and definition writes are serialized behind `IDistributedLock` with injective length-prefixed lock keys; enable `SeqodometerLockingOptions.RequireDistributedLock = true` in clustered deployments, or implement `IsNativelyAtomic => true` for single-command atomic backends (e.g., Redis Lua).',
    '',
    '## Full Single-File Reference',
    '',
    `- [llms-full.txt](${baseUrl}llms-full.txt): Complete concatenated Markdown handbook covering installation, architecture, EF Core integration, DI, distributed locks, error codes, and the ASP.NET Core MVC sample.`,
    '',
  ];

  const fullParts: string[] = [
    `# Seqodometer Complete Documentation v${version} (llms-full.txt)`,
    '',
    `> Auto-generated from Seqodometer v${version} documentation for AI coding agents and LLMs. Target framework: \`.NET 10\`.`,
    '',
  ];

  for (const section of sections) {
    llmsLines.push(`## ${section.title}`, '');
    for (const docId of section.docIds) {
      const doc = processedMap.get(docId);
      if (!doc) {
        continue;
      }
      llmsLines.push(`- [${doc.title}](${doc.llmsPath}) ([HTML](${doc.htmlPath})): ${doc.summary}`);

      fullParts.push('---', '');
      fullParts.push(`<!-- Source: ${doc.htmlPath} | Markdown: ${doc.llmsPath} -->`);
      fullParts.push('');
      fullParts.push(doc.markdown.trim());
      fullParts.push('');
    }
    llmsLines.push('');
  }

  return {
    llmsTxt: `${llmsLines.join('\n').trimEnd()}\n`,
    llmsFullTxt: `${fullParts.join('\n').trimEnd()}\n`,
    docs: [...processedMap.values()],
  };
}

async function writeArtifacts(targetDir: string, artifacts: GeneratedArtifacts): Promise<void> {
  await fs.mkdir(targetDir, {recursive: true});
  await fs.writeFile(path.join(targetDir, 'llms.txt'), artifacts.llmsTxt, 'utf8');
  await fs.writeFile(path.join(targetDir, 'llms-full.txt'), artifacts.llmsFullTxt, 'utf8');

  for (const doc of artifacts.docs) {
    const outPath = path.join(targetDir, 'llms', `${doc.id}.md`);
    await fs.mkdir(path.dirname(outPath), {recursive: true});
    await fs.writeFile(outPath, doc.markdown, 'utf8');
  }
}

export default function llmsTxtPlugin(context: LoadContext): Plugin<GeneratedArtifacts> {
  return {
    name: 'seqodometer-llms-txt',

    async loadContent() {
      const artifacts = await generateArtifacts(context.siteDir, context.siteConfig.baseUrl);
      const devStaticDir = path.join(context.siteDir, '.docusaurus', 'llms');
      await writeArtifacts(devStaticDir, artifacts);
      return artifacts;
    },

    async postBuild({outDir, content}) {
      const artifacts = content ?? (await generateArtifacts(context.siteDir, context.siteConfig.baseUrl));
      await writeArtifacts(outDir, artifacts);
    },
  };
}
