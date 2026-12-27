import { formatDate } from './App';
import score from './data/score.json';

const percent = (part: number) => Math.round((part / score.problems) * 100);

const rows = [
  { label: 'Fixed on the first try', value: score.firstTry },
  { label: 'Fixed after the reasons went back to the AI', value: score.fixedInTheEnd },
  { label: 'Fixed with words that make sense', value: score.makesSense },
];

export function Score() {
  return (
    <section className="band score" aria-labelledby="score">
      <div>
        <h2 id="score">How well it works</h2>
        <p>{score.problems} problems planted across {score.pages} made-up pages, fixed by {score.model}, a small free model, with no human help on {formatDate(score.date)}.</p>
      </div>
      <dl>
        {rows.map(({ label, value }) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd><b>{percent(value)}%</b> <span>{value} of {score.problems}</span><i style={{ width: `${percent(value)}%` }} /></dd>
          </div>
        ))}
      </dl>
      <div className="method">
        <p>The checker only asks whether a name exists, so a button called “button” would pass. The last bar uses a stricter test that asks whether the name says the right thing.</p>
        <p>These pages are small, so real sites will be harder. Automatic checks also miss many barriers. A page that passes still needs trying with a keyboard and a screen reader.</p>
      </div>
    </section>
  );
}
