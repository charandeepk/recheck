import { useState, type ChangeEvent } from 'react';

interface Props { available: boolean; busy: string; error: string; onVisit: (address: string) => void; onCheck: (html: string) => void }

export function PageForm({ available, busy, error, onVisit, onCheck }: Props) {
  const [way, setWay] = useState<'address' | 'code'>('address');
  const [address, setAddress] = useState('');
  const [html, setHtml] = useState('');
  const [refused, setRefused] = useState('');

  async function openFile(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = ''; // so the same file can be picked again after a change
    if (!file) return;
    setRefused('');
    if (/\.html?$/i.test(file.name)) setHtml(await file.text());
    else setRefused('Choose a file that ends in .html or .htm. Other kinds of code can’t be checked.');
  }

  function check() {
    const isHtml = /<[a-z!][^>]*>/i.test(html);
    setRefused(isHtml ? '' : 'That doesn’t look like HTML. Open your page in a browser, choose View page source, and copy everything.');
    if (isHtml) onCheck(html);
  }

  if (!available) return <p className="start">This preview only plays the examples below. The full version checks any public page.</p>;
  return (
    <div className="start">
      <div className="tabs" role="group" aria-label="How to give Recheck your page">
        <button aria-pressed={way === 'address'} onClick={() => setWay('address')}>Web address</button>
        <button aria-pressed={way === 'code'} onClick={() => setWay('code')}>Code or file</button>
      </div>

      {way === 'address' ? (
        <form onSubmit={e => { e.preventDefault(); onVisit(address); }}>
          <label htmlFor="address">Type the address of any public page</label>
          <div className="row">
            <input id="address" value={address} onChange={e => setAddress(e.target.value)} aria-describedby="address-help" inputMode="url" autoCapitalize="none" spellCheck={false} placeholder="example.com" required />
            <button className="main" disabled={!!busy}>{busy === 'visit' ? 'Checking' : 'Check this page'}</button>
          </div>
          <p id="address-help">Recheck works on a copy, so the real website never changes. Pages behind a sign-in won’t work.</p>
        </form>
      ) : (
        <form onSubmit={e => { e.preventDefault(); check(); }}>
          <label htmlFor="html">Paste the HTML of your page</label>
          <textarea id="html" value={html} onChange={e => setHtml(e.target.value)} aria-describedby="html-help" rows={7} spellCheck={false} required />
          <div className="row">
            <label className="file">Open an HTML file<input type="file" accept=".html,.htm" onChange={openFile} /></label>
            <button className="main" disabled={!!busy}>{busy === 'check' ? 'Checking' : 'Check this code'}</button>
          </div>
          <p id="html-help">Parts of the code are sent to an AI service, so leave out anything private.</p>
        </form>
      )}
      <p role="status">{busy && 'Opening the page and testing it. This usually takes under a minute, or longer if nobody has used Recheck for a while.'}</p>
      {(way === 'code' && refused || error) && <p role="alert" className="error">{way === 'code' && refused || error}</p>}
    </div>
  );
}
