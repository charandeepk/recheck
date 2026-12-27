import { useState } from 'react';

const limit = 20_000; // the same as Limits.PageLength in the API

export function OwnPage({ available, busy, error, onCheck }: { available: boolean; busy: boolean; error: string; onCheck: (html: string) => void }) {
  const [html, setHtml] = useState('');
  if (!available) return <p className="clear">This preview has no server behind it, so it only plays the recorded examples. Checking your own page works in the full version.</p>;
  return (
    <form className="own" onSubmit={e => { e.preventDefault(); onCheck(html); }}>
      <label htmlFor="html">HTML of your page</label>
      <p id="html-help">Up to {limit.toLocaleString('en')} characters. Scripts won’t run and outside files won’t load, so include the styles in the page. The code is sent to an AI service, so don’t paste anything private.</p>
      <textarea id="html" value={html} onChange={e => setHtml(e.target.value)} aria-describedby="html-help" rows={14} spellCheck={false} required maxLength={limit} />
      <button className="main" disabled={busy}>{busy ? 'Checking the page' : 'Check this page'}</button>
      <p role="status">{busy && 'The free server sleeps when nobody uses it. Waking it can take a minute.'}</p>
      {error && <p role="alert" className="error">{error}</p>}
    </form>
  );
}
