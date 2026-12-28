import { useState, type RefObject } from 'react';
import { contrast, splitEdit, spokenChanges } from './page';
import { current, proposed, type Review } from './review';
import type { Attempt, Issue } from './types';

interface Props {
  review: Review; heading: RefObject<HTMLHeadingElement | null>; busy: string; error: string;
  onSelect: (rule: string) => void; onSuggest: (rule: string, note?: string) => void;
  onDecide: (type: 'approve' | 'skip' | 'undo') => void;
}

const batch = 5; // the same as Fixer.MostElements in the API

export function Problem(props: Props) {
  const { review, heading, busy, error, onSelect, onSuggest, onDecide } = props;
  const issue = current(review, review.issues.find(i => i.rule === review.selected)!);
  const suggestion = review.suggestions[issue.rule];
  const attempts = suggestion?.attempts ?? [];
  const last = attempts.at(-1);
  const decision = review.decisions[issue.rule];
  const working = busy === issue.rule;
  const solved = !decision && solvedElsewhere(review, issue);
  const fits = proposed(review) !== null;
  const done = review.issues.every(i => review.decisions[i.rule] || solvedElsewhere(review, i));

  return (
    <section className="problem" aria-label="Problems">
      <ol className="list">
        {review.issues.map(found => {
          const i = current(review, found);
          const state = review.decisions[i.rule] ?? (solvedElsewhere(review, i) ? 'solved' : 'open');
          return (
            <li key={i.rule}>
              <button aria-current={i.rule === issue.rule} className={state} onClick={() => onSelect(i.rule)}>
                <span>{plain[i.rule]?.title ?? i.help}</span>
                <small>{{ approved: 'Fixed', skipped: 'Skipped', solved: 'Fixed by another change', open: i.elements.length > 1 ? `${i.elements.length} places` : '1 place' }[state]}</small>
              </button>
            </li>
          );
        })}
      </ol>

      <div className="detail">
        <h3 ref={heading} tabIndex={-1}>{plain[issue.rule]?.title ?? issue.help}</h3>
        <p>{plain[issue.rule]?.who ?? issue.help} <span className="wcag">WCAG {issue.wcag.join(', ')}</span></p>

        {!attempts.length && !working && !solved && (
          <>
            <pre tabIndex={0}><code>{issue.elements.slice(0, batch).map(e => e.html).join('\n')}</code></pre>
            {issue.elements.length > batch && <p>These are the first {batch} of {issue.elements.length} places. The AI works on a few at a time, so each fix stays easy to review.</p>}
            <button className="main" disabled={!!busy} onClick={() => onSuggest(issue.rule)}>Suggest a fix</button>
          </>
        )}
        {solved && <p className="result pass">An earlier fix solved this one too, so there’s nothing left to change.</p>}

        <ol className="attempts">{attempts.map(a => <AttemptView key={a.number} attempt={a} issue={issue} outline={suggestion!.outline} />)}</ol>
        <p role="status">{working && (attempts.length ? 'Sending the reasons back to the AI' : 'Asking the AI for a fix, then testing it. This can take half a minute.')}</p>
        {error && <p role="alert" className="error">{error}</p>}

        {!working && last && !decision && (
          <>
            {last.passed && toConfirm(issue.rule, last) && <p className="confirm"><b>Check this yourself.</b> {toConfirm(issue.rule, last)}</p>}
            {!last.passed && attempts.length > 1 && <p className="confirm"><b>This one needs a person.</b> The AI used all its attempts and no fix passed.</p>}
            {last.passed && !fits && <p className="confirm">This fix was made on top of an earlier one. Approve the earlier fixes first, or skip this.</p>}
            <div className="actions">
              {last.passed && <button className="main" disabled={!fits} onClick={() => onDecide('approve')}>Approve fix</button>}
              <button onClick={() => onDecide('skip')}>{last.passed ? 'Skip it' : 'Leave as it is'}</button>
            </div>
            {review.live && <Note key={issue.rule} onSend={note => onSuggest(issue.rule, note)} />}
          </>
        )}
        {review.earlier && !busy && <button className="link" onClick={() => onDecide('undo')}>Undo last decision</button>}
        {done && (
          <div className="done">
            <h3>That was the last one</h3>
            {review.html === review.original
              ? <p>You didn’t approve any fixes, so the code is the same as before.</p>
              : <><p>Take the fixed code and put it on your website, or send it to whoever looks after the site.</p><TakeCode text={review.html} /></>}
          </div>
        )}
      </div>
    </section>
  );
}

function AttemptView({ attempt, issue, outline }: { attempt: Attempt; issue: Issue; outline: string }) {
  const change = (
    <>
      <p>{attempt.explanation}</p>
      <pre tabIndex={0}><code>{attempt.edits.map((edit, i) => {
        const { start, removed, added, end } = splitEdit(edit);
        return <span className="edit" key={i}>{start}{removed && <del>{removed}</del>}{added && <ins>{added}</ins>}{end}{'\n'}</span>;
      })}</code></pre>
    </>
  );
  if (!attempt.passed) return (
    <li>
      <p className="result fail">Try {attempt.number} was refused. {attempt.refused.map(reason => `${reason.split(':')[0]!.replace(/\.$/, '')}.`).join(' ')}</p>
      <details>
        <summary>See this try and what the AI was told</summary>
        {change}
        <ul>{attempt.refused.map(reason => <li key={reason}>{reason}</li>)}</ul>
      </details>
    </li>
  );

  const heard = spokenChanges(outline, attempt.report!.outline);
  const left = attempt.report!.issues.find(i => i.rule === issue.rule)?.elements.length ?? 0;
  const colours = issue.elements.slice(0, batch).map(contrast).filter((c, i, all) => c !== null && all.findIndex(o => o?.text === c.text && o.ground === c.ground) === i).filter(c => c !== null);
  return (
    <li>
      {change}
      {(heard.before.length > 0 || heard.after.length > 0) && (
        <dl className="heard">
          <div><dt>Screen reader got</dt>{heard.before.length ? heard.before.map((l, i) => <dd key={i}>{l}</dd>) : <dd>nothing</dd>}</div>
          <div><dt>Now it gets</dt>{heard.after.length ? heard.after.map((l, i) => <dd key={i}>{l}</dd>) : <dd>nothing</dd>}</div>
        </dl>
      )}
      {colours.length > 0 && (
        <ul className="colours">{colours.map((c, i) => <li key={i}><span style={{ background: `linear-gradient(90deg, ${c.text} 50%, ${c.ground} 50%)` }} />Text and background were {c.ratio} to 1 and need {c.needed} to 1</li>)}</ul>
      )}
      <p className="result pass">Try {attempt.number} passed. {left ? `Fixed ${issue.elements.length - left} of ${issue.elements.length} places` : 'The problem is gone'} and nothing else broke.</p>
    </li>
  );
}

function Note({ onSend }: { onSend: (note: string) => void }) {
  const [note, setNote] = useState('');
  return (
    <form className="note" onSubmit={e => { e.preventDefault(); onSend(note); }}>
      <label htmlFor="note">Ask for a different fix</label>
      <input id="note" value={note} onChange={e => setNote(e.target.value)} placeholder="The photo shows our front desk" maxLength={500} required />
      <button>Try again</button>
    </form>
  );
}

function TakeCode({ text }: { text: string }) {
  const [said, setSaid] = useState('');
  const copy = () => navigator.clipboard.writeText(text).then(() => setSaid('Copied'), () => setSaid('Your browser blocked copying'));
  function download() {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([text], { type: 'text/html' }));
    link.download = 'fixed-page.html';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 10_000);
  }
  return (
    <div className="actions">
      <button className="main" onClick={copy}>Copy the fixed code</button>
      <button onClick={download}>Download it</button>
      <span role="status">{said}</span>
    </div>
  );
}

/** Fixing one problem can fix another, such as a link whose only content is a picture with no description. */
function solvedElsewhere(review: Review, issue: Issue) {
  return review.live
    ? !review.report.issues.some(i => i.rule === issue.rule)
    : !review.suggestions[issue.rule];
}

/** What a passing check can't tell, so the person approving has to. */
function toConfirm(rule: string, attempt: Attempt) {
  if (attempt.hidesMore) return 'This hides something from screen readers. Is it only decoration?';
  if (rule === 'image-alt') return 'The AI only saw the code, not the picture. Does the description match it?';
  if (/-name$|^label$|-title$/.test(rule)) return 'The browser knows there is a name now, not whether it’s the right one. Is it?';
  return '';
}

/** The common problems in plain words. Others use axe's own wording. */
const plain: Record<string, { title: string; who: string }> = {
  'button-name': { title: 'Button with no name', who: 'A blind person hears “button” and can’t tell what it does.' },
  'link-name': { title: 'Link with no name', who: 'A blind person hears “link” and can’t tell where it goes.' },
  'image-alt': { title: 'Picture with no description', who: 'A blind person isn’t told what the picture shows.' },
  'label': { title: 'Field with no label', who: 'A blind person reaches the field and isn’t told what to type.' },
  'select-name': { title: 'List with no label', who: 'A blind person hears the choices but not the question.' },
  'color-contrast': { title: 'Text too faint to read', who: 'People with low vision, or anyone in bright sun, can’t read it.' },
  'html-has-lang': { title: 'Page language not set', who: 'A screen reader may read the page in the wrong accent or language.' },
  'html-lang-valid': { title: 'Page language not valid', who: 'A screen reader may read the page in the wrong accent or language.' },
  'document-title': { title: 'Page with no title', who: 'A person moving between tabs can’t tell which page this is.' },
  'list': { title: 'Broken list', who: 'A screen reader can’t say how many items there are or move between them.' },
  'frame-title': { title: 'Embedded page with no title', who: 'A blind person can’t tell what the embedded page is for.' },
  'link-in-text-block': { title: 'Link looks like normal text', who: 'People who can’t tell the colours apart won’t notice there is a link.' },
  'target-size': { title: 'Buttons or links too small', who: 'People with shaky hands, or on a phone, tap the wrong one.' },
  'valid-lang': { title: 'Language of a passage not valid', who: 'A screen reader may read that part in the wrong accent or language.' },
  'label-content-name-mismatch': { title: 'Spoken name doesn’t match the text', who: 'A person using voice control says the words they see, and nothing happens.' },
  'role-img-alt': { title: 'Picture with no description', who: 'A blind person isn’t told what the picture shows.' },
  'svg-img-alt': { title: 'Drawing with no description', who: 'A blind person isn’t told what the drawing shows.' },
  'input-button-name': { title: 'Button with no name', who: 'A blind person hears “button” and can’t tell what it does.' },
  'aria-command-name': { title: 'Button or link with no name', who: 'A blind person can’t tell what it does.' },
  'aria-hidden-focus': { title: 'Hidden item still gets focus', who: 'A person using a keyboard lands on something a screen reader won’t announce.' },
  'listitem': { title: 'List item outside a list', who: 'A screen reader can’t say how many items there are or move between them.' },
  'nested-interactive': { title: 'Button inside another button', who: 'A person using a keyboard or screen reader may not be able to use the inner one.' },
  'scrollable-region-focusable': { title: 'Scrolling area needs a mouse', who: 'A person using only a keyboard can’t scroll it.' },
  'meta-viewport': { title: 'Zoom is blocked', who: 'People with low vision can’t enlarge the page on a phone.' },
};
