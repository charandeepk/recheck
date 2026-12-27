import { useState } from 'react';

interface Props { available: boolean; busy: string; error: string; onVisit: (address: string) => void; onCheck: (html: string) => void }

export function OwnPage({ available, busy, error, onVisit, onCheck }: Props) {
  const [address, setAddress] = useState('');
  const [html, setHtml] = useState('');
  if (!available) return <p className="clear">This preview has no server behind it, so it only plays the recorded examples. Checking any website works in the full version.</p>;
  return (
    <div className="own">
      <form onSubmit={e => { e.preventDefault(); onVisit(address); }}>
        <label htmlFor="address">Web address</label>
        <p id="address-help">Any public page. Recheck reads a copy, so the real site never changes. Pages behind a sign-in won’t work.</p>
        <input id="address" value={address} onChange={e => setAddress(e.target.value)} aria-describedby="address-help" inputMode="url" autoCapitalize="none" spellCheck={false} placeholder="example.com" required />
        <button className="main" disabled={!!busy}>{busy === 'visit' ? 'Checking the site' : 'Check this site'}</button>
      </form>
      <p role="status">{busy && 'This can take a minute if nobody has used the server for a while.'}</p>
      {error && <p role="alert" className="error">{error}</p>}
      <details>
        <summary>Paste HTML instead</summary>
        <form onSubmit={e => { e.preventDefault(); onCheck(html); }}>
          <label htmlFor="html">HTML of the page</label>
          <p id="html-help">Parts of the code are sent to an AI service, so don’t paste anything private.</p>
          <textarea id="html" value={html} onChange={e => setHtml(e.target.value)} aria-describedby="html-help" rows={12} spellCheck={false} required />
          <button className="main" disabled={!!busy}>{busy === 'check' ? 'Checking the page' : 'Check this page'}</button>
        </form>
      </details>
    </div>
  );
}
