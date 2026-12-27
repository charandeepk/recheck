import { useState } from 'react';
import { highlighted, withBase } from './page';
import { current, proposed, type Review } from './review';

const views = { original: 'Original', now: 'With approved fixes', next: 'With this fix' };

export function Preview({ review }: { review: Review }) {
  const [picked, setPicked] = useState<keyof typeof views>('now');
  const next = review.decisions[review.selected] ? null : proposed(review);
  const view = picked === 'next' && !next ? 'now' : picked;
  const html = { original: review.original, now: review.html, next: next ?? review.html }[view];
  const issue = review.issues.find(i => i.rule === review.selected);
  const broken = view === 'original' || (view === 'now' && review.decisions[review.selected] !== 'approved');

  return (
    <section className="preview" aria-label="The page">
      <div className="tabs" role="group" aria-label="Version to show">
        {(Object.keys(views) as (keyof typeof views)[]).map(id => (
          <button key={id} aria-pressed={view === id} disabled={id === 'next' && !next} onClick={() => setPicked(id)}>{views[id]}</button>
        ))}
      </div>
      <iframe title={`${views[view]}: the page being reviewed`} sandbox="" srcDoc={withBase(broken && issue ? highlighted(html, view === 'original' ? issue.elements : current(review, issue).elements) : html, review.address)} />
    </section>
  );
}
