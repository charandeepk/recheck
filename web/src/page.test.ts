import { expect, test } from 'vitest';
import concert from './data/concert.json';
import { applyEdits, contrast, splitEdit, spoken, spokenChanges, withBase } from './page';
import { openLive, openRecording, proposed, reduce } from './review';
import type { Recording } from './types';

test('an edit fits only when its text is there exactly once', () => {
  expect(applyEdits('<b>a</b>', [{ find: 'a', replace: '$&' }])).toBe('<b>$&</b>');
  expect(applyEdits('aa', [{ find: 'a', replace: 'b' }])).toBeNull();
});

test('an edit is split around the part that changed', () => {
  expect(splitEdit({ find: '<img src="a">', replace: '<img src="a" alt="b">' })).toEqual({ start: '<img src="a"', removed: '', added: ' alt="b"', end: '>' });
});

test('outline lines become words', () => {
  expect(spoken('- button "Search":')).toBe('button, “Search”');
  expect(spoken('  - button:')).toBe('button, no name');
  expect(spoken('- paragraph: Hello')).toBe('paragraph: Hello');
  expect(spokenChanges('- button\n- img', '- button "Go"\n- img')).toEqual({ before: ['button, no name'], after: ['button, “Go”'] });
});

test('contrast figures are read from the checker', () => {
  const problem = 'Element has insufficient color contrast of 1.91 (foreground color: #bbbbbb, background color: #ffffff, font size: 12.0pt (16px), font weight: normal). Expected contrast ratio of 4.5:1';
  expect(contrast({ selector: 'p', html: '', problem })).toEqual({ ratio: '1.91', text: '#bbbbbb', ground: '#ffffff', needed: '4.5' });
});

test('approving every recorded fix gives the page that was tested, and undo goes back', () => {
  const start = openRecording(concert as Recording);
  let review = start;
  for (const issue of start.issues) {
    review = reduce(review, { type: 'select', rule: issue.rule })!;
    if (proposed(review)) review = reduce(review, { type: 'approve' })!;
  }
  const passed = Object.values(concert.fixes as unknown as Recording['fixes']).map(a => a.at(-1)!).filter(a => a.passed);
  expect(review.html).toBe(passed.at(-1)!.html);
  expect(reduce(review, { type: 'undo' })!.html).not.toBe(review.html);
});

test('a big problem stays open until every place is fixed', () => {
  const report = (places: number) => ({
    issues: places ? [{ rule: 'r', help: '', impact: '', wcag: [], elements: Array.from({ length: places }, () => ({ selector: '', html: '', problem: '' })) }] : [],
    outline: '', facts: { text: '', scripts: 0, outsideStyles: 0 },
  });
  const fix = (find: string, replace: string, left: number) =>
    ({ number: 1, explanation: '', edits: [{ find, replace }], hidesMore: false, refused: [], passed: true, html: replace, report: report(left) });
  const approve = (review: ReturnType<typeof reduce>, attempt: ReturnType<typeof fix>) =>
    reduce(reduce(reduce(review, { type: 'ask', rule: 'r' }), { type: 'attempt', rule: 'r', attempt }), { type: 'approve' })!;

  const first = approve(openLive('one', report(7)), fix('one', 'two', 2));
  expect(first).toMatchObject({ html: 'two', decisions: {}, suggestions: {} });
  expect(approve(first, fix('two', 'three', 0))).toMatchObject({ html: 'three', decisions: { r: 'approved' } });
});

test('a copied page is told where its files are', () => {
  expect(withBase('<head lang="en"><title>', 'https://a.example/?b="1"&c')).toBe('<head lang="en"><base href="https://a.example/?b=&quot;1&quot;&amp;c"><title>');
  expect(withBase('<base href="/x">', 'https://a.example/')).toBe('<base href="/x">');
});
