import { createParser } from 'eventsource-parser';
import type { Attempt, Report } from './types';

const post = async (path: string, body: object, signal?: AbortSignal) => {
  const response = await fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal })
    .catch(e => { throw e.name === 'AbortError' ? e : new Error('The server can’t be reached. Check your connection and try again.'); });
  if (response.ok) return response;
  if (response.status === 429) throw new Error('That’s a lot of requests in a short time. Wait a minute and try again.');
  const problem = await response.json().catch(() => null);
  throw new Error(problem?.detail ?? 'Something went wrong on the server. Try again.');
};

/** The server fetches the page, because a browser isn't allowed to read other sites. */
export const openSite = async (address: string, signal?: AbortSignal): Promise<{ address: string; html: string; report: Report }> =>
  (await post('/api/open', { address }, signal)).json();

export const checkPage = async (html: string, signal?: AbortSignal): Promise<Report> => (await post('/api/check', { html }, signal)).json();

/** Calls onAttempt each time the server has tested another attempt. */
export async function suggestFix(input: { html: string; rule: string; address: string; note?: string }, onAttempt: (attempt: Attempt) => void, signal?: AbortSignal) {
  const { body } = await post('/api/fix', input, signal);
  let error = '';
  const parser = createParser({
    onEvent: ({ event, data }) => {
      if (event === 'attempt') onAttempt(JSON.parse(data));
      if (event === 'error') error = JSON.parse(data).message;
    },
  });
  const reader = body!.pipeThrough(new TextDecoderStream()).getReader();
  for (let part = await reader.read(); !part.done; part = await reader.read()) parser.feed(part.value);
  if (error) throw new Error(error);
}
