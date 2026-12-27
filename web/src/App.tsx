import { useEffect, useReducer, useRef, useState } from 'react';
import { checkPage, openSite, suggestFix } from './api';
import busTimes from './data/bus-times.json';
import concert from './data/concert.json';
import { OwnPage } from './OwnPage';
import { Preview } from './Preview';
import { Problem } from './Problem';
import { openLive, openRecording, reduce } from './review';
import { Score } from './Score';
import type { Recording } from './types';

const recordings: Record<string, { label: string; run: Recording }> = {
  concert: { label: 'Concert page', run: concert as Recording },
  buses: { label: 'Bus times', run: busTimes as Recording },
};
const hasServer = import.meta.env.MODE !== 'preview';

export function App() {
  const [tab, setTab] = useState('concert');
  const [review, act] = useReducer(reduce, recordings.concert!.run, openRecording);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState('');
  const request = useRef<AbortController>(null);
  const detail = useRef<HTMLHeadingElement>(null);

  useEffect(() => () => request.current?.abort(), []);

  async function run(what: string, work: (signal: AbortSignal) => Promise<void>) {
    request.current?.abort();
    const mine = request.current = new AbortController();
    setBusy(what);
    setError('');
    try { await work(mine.signal); }
    catch (e) { if (!mine.signal.aborted) setError((e as Error).message); }
    finally { if (request.current === mine) setBusy(''); }
  }

  function open(id: string) {
    request.current?.abort();
    setBusy('');
    setError('');
    setTab(id);
    act({ type: 'open', review: recordings[id] ? openRecording(recordings[id].run) : null });
  }

  const check = (html: string) => run('check', async signal => act({ type: 'open', review: openLive(html, await checkPage(html, signal)) }));

  const visit = (typed: string) => run('visit', async signal => {
    const { address, html, report } = await openSite(typed, signal);
    act({ type: 'open', review: openLive(html, report, address) });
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

  const recording = recordings[tab]?.run;
  return (
    <>
      <header className="band">
        <p className="name">Recheck</p>
        <h1>The AI fixes the page. A&nbsp;browser checks its work.</h1>
        <p>Recheck finds what blocks disabled people on a web page, suggests a fix, then tests the page again. A fix that fails goes back to the AI. Nothing changes until you approve it.</p>
      </header>

      <main>
        <div className="tabs" role="group" aria-label="Page to review">
          {Object.entries(recordings).map(([id, { label }]) => <button key={id} aria-pressed={tab === id} onClick={() => open(id)}>{label}</button>)}
          <button aria-pressed={tab === 'own'} onClick={() => open('own')}>Any website</button>
        </div>
        {recording && <p className="source">A made-up page with a recorded run, made by {recording.model} on {formatDate(recording.date)}.</p>}

        {!review && <OwnPage available={hasServer} busy={busy} error={error} onVisit={visit} onCheck={check} />}
        {review?.address && <p className="source">A copy of <a href={review.address}>{review.address}</a>. Nothing here changes the real site.</p>}
        {review?.live && review.report.facts.scripts > 0 && review.report.facts.text.trim().length < 200 && (
          <p className="confirm">This page has almost no text until its scripts run, and Recheck doesn’t run scripts. Most of it wasn’t checked.</p>
        )}
        {review?.live && !review.address && review.report.facts.outsideStyles > 0 && (
          <p className="confirm">This page keeps styles in other files, which don’t load with pasted code. Problems with faint text may be missed or wrong.</p>
        )}
        {review && review.issues.length === 0 && (
          <div className="clear">
            <h2>No problems found</h2>
            <p>The automatic check passed. It can’t find everything, so also try the page with a keyboard and a screen reader.</p>
            <button onClick={() => open('own')}>Check another site</button>
          </div>
        )}
        {review && review.issues.length > 0 && (
          <div className="review">
            <Preview key={review.original} review={review} />
            <Problem review={review} heading={detail} busy={busy} error={error} onSelect={rule => { setError(''); act({ type: 'select', rule }); }}
              onSuggest={suggest} onDecide={decide} onRestart={() => open(tab)} />
          </div>
        )}
      </main>

      <Score />
    </>
  );
}

export const formatDate = (date: string) => new Date(`${date}T00:00`).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
