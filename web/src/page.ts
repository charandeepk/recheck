import type { Edit, Element, Recording, Suggestion } from './types';

/** Makes the edits, or returns null if the page has changed so much that one no longer fits. */
export function applyEdits(html: string, edits: Edit[]): string | null {
  for (const { find, replace } of edits) {
    if (html.split(find).length !== 2) return null;
    html = html.replace(find, () => replace);
  }
  return html;
}

/** Splits an edit into what stayed the same at both ends and what changed in the middle. */
export function splitEdit({ find, replace }: Edit) {
  const most = Math.min(find.length, replace.length);
  let start = 0;
  while (start < most && find[start] === replace[start]) start++;
  let end = 0;
  while (end < most - start && find.at(-1 - end) === replace.at(-1 - end)) end++;
  return {
    start: find.slice(0, start),
    removed: find.slice(start, find.length - end),
    added: replace.slice(start, replace.length - end),
    end: find.slice(find.length - end),
  };
}

/** The lines a screen reader would get that differ between two versions of the page. */
export function spokenChanges(before: string, after: string) {
  const only = (from: string, other: string) => {
    const left = other.split('\n').map(spoken);
    return from.split('\n').map(spoken).filter(line => {
      const at = left.indexOf(line);
      if (at >= 0) left.splice(at, 1);
      return at < 0 && line !== '';
    });
  };
  return { before: only(before, after), after: only(after, before) };
}

const needsName = /^(button|link|textbox|searchbox|combobox|checkbox|switch|spinbutton|img|progressbar|slider|radio)$/;

const roleWords: Record<string, string> = { textbox: 'text field', searchbox: 'search field', spinbutton: 'number field', combobox: 'drop-down list', img: 'picture' };

/** Turns a line of Playwright's outline, such as `- button "Search":`, into words. */
export function spoken(line: string): string {
  const [, role = '', name, rest = ''] = line.trim().match(/^-?\s*'?([\w/]+)(?: "((?:[^"\\]|\\.)*)")?(.*?)'?$/) ?? [];
  if (!role || role.startsWith('/')) return '';
  const word = roleWords[role] ?? role;
  const value = rest.replace(/\[(?!checked|level)[^\]]*\]/g, '').replace(/^\s*:\s*|:\s*$/g, '').trim();
  if (name) return `${word}, “${name}”`;
  if (needsName.test(role)) return `${word}, no name`;
  return value ? `${word}: ${value}` : word;
}

export function contrast(element: Element) {
  const [, ratio, text, ground] = element.problem.match(/contrast of ([\d.]+) \(foreground color: (#\w+), background color: (#\w+)/) ?? [];
  const needed = element.problem.match(/ratio of ([\d.]+):1/)?.[1];
  return ratio && text && ground && needed ? { ratio, text, ground, needed } : null;
}

/** The page with the broken elements outlined. It is shown in a frame that can't run scripts. */
export function highlighted(html: string, elements: Element[]) {
  const marks = elements.map(e => `${e.selector}{outline:4px solid #d4145a!important;outline-offset:3px!important}`).join('');
  return `${html}<style>${marks.replaceAll('</', '')}</style>`;
}

/** Lets a copied page find its own pictures and style sheets. */
export function withBase(html: string, address: string) {
  if (!address || /<base\s[^>]*href/i.test(html)) return html;
  const base = `<base href="${address.replaceAll('&', '&amp;').replaceAll('"', '&quot;')}">`;
  return /<head[^>]*>/i.test(html) ? html.replace(/<head[^>]*>/i, head => head + base) : base + html;
}

/** Each recorded fix was made on top of the ones before it, so each gets the outline of the last one that passed. */
export function recordedSuggestions({ report, fixes }: Recording): Record<string, Suggestion> {
  let { outline } = report;
  return Object.fromEntries(Object.entries(fixes).map(([rule, attempts]) => {
    const suggestion = { attempts, outline };
    outline = attempts.at(-1)?.report?.outline ?? outline;
    return [rule, suggestion];
  }));
}
