import { applyEdits, recordedSuggestions } from './page';
import type { Attempt, Recording, Report, Suggestion } from './types';

export type Decision = 'approved' | 'skipped';

/** One page being reviewed. `issues` keeps the problems found at the start, so the list doesn't shrink while you work. */
export interface Review {
  live: boolean;
  address: string; // empty if the page was pasted or recorded
  original: string;
  html: string;
  report: Report;
  issues: Report['issues'];
  decisions: Record<string, Decision>;
  suggestions: Record<string, Suggestion>;
  selected: string;
  earlier: Review | null; // for Undo
}

export type Action =
  | { type: 'open'; review: Review | null }
  | { type: 'select'; rule: string }
  | { type: 'ask'; rule: string }
  | { type: 'attempt'; rule: string; attempt: Attempt }
  | { type: 'approve' } | { type: 'skip' } | { type: 'undo' };

const start = (live: boolean, address: string, html: string, report: Report, suggestions: Review['suggestions']): Review => ({
  live, address, original: html, html, report, issues: report.issues, suggestions, decisions: {}, selected: report.issues[0]?.rule ?? '', earlier: null,
});
export const openRecording = (recording: Recording) => start(false, '', recording.html, recording.report, recordedSuggestions(recording));
export const openLive = (html: string, report: Report, address = '') => start(true, address, html, report, {});

/** The problem as it is now. On a big page an approved fix can leave more places to do. */
export const current = (review: Review, issue: Report['issues'][number]) =>
  (review.live && review.report.issues.find(i => i.rule === issue.rule)) || issue;

/** The page as it would be with the selected fix, or null if there is none or it no longer fits. */
export function proposed(review: Review): string | null {
  const last = review.suggestions[review.selected]?.attempts.at(-1);
  if (!last?.passed) return null;
  return review.live ? last.html : applyEdits(review.html, last.edits);
}

export function reduce(review: Review | null, action: Action): Review | null {
  if (action.type === 'open') return action.review;
  if (!review) return null;
  const { selected } = review;
  switch (action.type) {
    case 'select': return { ...review, selected: action.rule };
    case 'ask': return { ...review, suggestions: { ...review.suggestions, [action.rule]: { attempts: [], outline: review.report.outline } } };
    case 'attempt': {
      const asked = review.suggestions[action.rule];
      return asked ? { ...review, suggestions: { ...review.suggestions, [action.rule]: { ...asked, attempts: [...asked.attempts, action.attempt] } } } : review;
    }
    case 'approve': {
      const html = proposed(review);
      const suggestion = review.suggestions[selected];
      if (!html || !suggestion) return review;
      const report = suggestion.attempts.at(-1)!.report!;
      if (review.live && report.issues.some(i => i.rule === selected))
        return { ...review, html, report, suggestions: decidedOnly(review), earlier: review };
      return decide(review, 'approved', {
        html,
        report,
        // Other live suggestions were tested on the page as it was, so they have to be made again.
        suggestions: review.live ? { [selected]: suggestion, ...decidedOnly(review) } : review.suggestions,
      });
    }
    case 'skip': return decide(review, 'skipped', {});
    case 'undo': return review.earlier;
  }
}

function decide(review: Review, decision: Decision, changes: Partial<Review>): Review {
  const decisions = { ...review.decisions, [review.selected]: decision };
  const next = review.issues.find(i => !decisions[i.rule]);
  return { ...review, ...changes, decisions, selected: next?.rule ?? review.selected, earlier: review };
}

const decidedOnly = (review: Review) => Object.fromEntries(Object.entries(review.suggestions).filter(([rule]) => review.decisions[rule]));
