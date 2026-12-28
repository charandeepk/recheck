import { useEffect, useReducer, useRef, useState } from 'react';
import { checkPage, openSite, suggestFix } from './api';
import busTimes from './data/bus-times.json';
import concert from './data/concert.json';
import { PageForm } from './PageForm';
import { Preview } from './Preview';
import { Problem } from './Problem';
import { openLive, openRecording, reduce, type Review } from './review';
import { Score } from './Score';
import type { Recording } from './types';

const recordings = [
  { id: 'concert', label: 'Concert page', run: concert as Recording },
  { id: 'buses', label: 'Bus times page', run: busTimes as Recording },
];
const none = { from: '', text: '' };
const hasServer = import.meta.env.MODE !== 'preview';

export function App() {
  const [shown, setShown] = useState(''); // the example on screen, if any
  const [review, act] = useReducer(reduce, null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState(none);
  const request = useRef<AbortController>(null);
  const top = useRef<HTMLHeadingElement>(null);
  const results = useRef<HTMLHeadingElement>(null);
  const detail = useRef<HTMLHeadingElement>(null);
  const opening = busy === 'visit' || busy === 'check';

  // The free server sleeps when nobody uses it, so wake it while the visitor is still typing.
  useEffect(() => { if (hasServer) fetch('/api/status').catch(() => {}); }, []);
  useEffect(() => () => request.current?.abort(), []);

  const page = review?.original;
  useEffect(() => {
    if (page === undefined) return;
    results.current?.focus({ preventScroll: true });
    results.current?.scrollIntoView();
  }, [page]);

  async function run(what: string, work: (signal: AbortSignal) => Promise<void>) {
    request.current?.abort();
    const mine = request.current = new AbortController();
    setBusy(what);
    setError(none);
    try { await work(mine.signal); }
    catch (e) { if (!mine.signal.aborted) setError({ from: what, text: (e as Error).message }); }
    finally { if (request.current === mine) setBusy(''); }
  }

  function show(next: Review | null, example = '') {
    setShown(example);
    act({ type: 'open', review: next });
  }

  function leave() {
    request.current?.abort();
    setBusy('');
    setError(none);
  }

  function openExample(id: string) {
    leave();
    show(openRecording(recordings.find(r => r.id === id)!.run), id);
  }

  function home() {
    leave();
    show(null);
    scrollTo(0, 0);
    top.current?.focus({ preventScroll: true });
  }

  const check = (html: string) => run('check', async signal => show(openLive(html, await checkPage(html, signal))));

  const visit = (typed: string) => run('visit', async signal => {
    const { address, html, report } = await openSite(typed, signal);
    show(openLive(html, report, address));
  });

  const suggest = (rule: string, note?: string) => run(rule, async signal => {
    act({ type: 'ask', rule });
    await suggestFix({ html: review!.html, address: review!.address, rule, note }, attempt => act({ type: 'attempt', rule, attempt }), signal);
  });

  // After a decision the next problem takes over the panel, so focus follows it there.
  function decide(type: 'approve' | 'skip' | 'undo') {
    act({ type });
    detail.current?.focus({ preventScroll: true });
  }

  const count = review?.issues.length ?? 0;
  const example = recordings.find(r => r.id === shown)?.run;
  return (
    <>
      <header className="band">
        <p className="name">Recheck</p>
        <div className="pitch">
          <h1 ref={top} tabIndex={-1}>Find what makes a web page hard to use, and fix it.</h1>
          <p>Recheck looks for things that shut people out, such as faint text and buttons with no name. AI suggests a fix for each one, and you decide.</p>
        </div>
        <PageForm available={hasServer} busy={opening ? busy : ''} error={error.from === 'visit' || error.from === 'check' ? error.text : ''} onVisit={visit} onCheck={check} />
      </header>

      <main>
        {!review && (
          <>
            <section aria-labelledby="steps">
              <h2 id="steps">How it works</h2>
              <ol className="steps">
                <li><b>Give it a page</b>Type an address above, or paste your code.</li>
                <li><b>See the problems</b>Each one says, in plain words, who it affects.</li>
                <li><b>Approve the fixes</b>AI suggests a change and a browser tests it. You approve it or skip it.</li>
                <li><b>Take the fixed code</b>Copy or download it, then put it on your website.</li>
              </ol>
            </section>
            <section className="examples" aria-labelledby="examples">
              <h2 id="examples">Just looking? Try an example</h2>
              <p>These are made-up pages with problems planted in them. The AI’s answers were saved earlier, so they open at once.</p>
              <div className="cards">
                {recordings.map(({ id, label, run }) => (
                  <button key={id} onClick={() => openExample(id)}><b>{label}</b><span>See its {run.report.issues.length} problems and fixes</span></button>
                ))}
              </div>
            </section>
          </>
        )}

        {review && (
          <div className="found">
            <h2 ref={results} tabIndex={-1}>{count === 0 ? 'No problems found' : `${count} ${count === 1 ? 'problem' : 'problems'} found`}</h2>
            <button onClick={home}>Check another page</button>
            {count > 0 && <p>Pick a problem, look at the fix, then approve it or skip it. When you’ve been through them all, you can take the fixed code.</p>}
            {count === 0 && <p>The automatic check passed. It can’t find everything, so also try the page with a keyboard and a screen reader.</p>}
            {review.address && <p className="source">This is a copy of <a href={review.address}>{review.address}</a>. Nothing here changes the real website.</p>}
            {example && <p className="source">This is an example: a made-up page, with fixes saved from {example.model} on {formatDate(example.date)}.</p>}
          </div>
        )}
        {review?.live && review.report.facts.scripts > 0 && review.report.facts.text.trim().length < 200 && (
          <p className="confirm">This page has almost no text until its scripts run, and Recheck doesn’t run scripts. Most of it wasn’t checked.</p>
        )}
        {review?.live && !review.address && review.report.facts.outsideStyles > 0 && (
          <p className="confirm">This page keeps styles in other files, which don’t load with pasted code. Problems with faint text may be missed or wrong.</p>
        )}
        {review && count > 0 && (
          <div className="review">
            <Preview key={review.original} review={review} />
            <Problem review={review} heading={detail} busy={busy} error={error.from === review.selected ? error.text : ''} onSelect={rule => { setError(none); act({ type: 'select', rule }); }}
              onSuggest={suggest} onDecide={decide} />
          </div>
        )}
      </main>

      <Score />
    </>
  );
}

export const formatDate = (date: string) => new Date(`${date}T00:00`).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
