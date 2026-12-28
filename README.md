# Recheck

Recheck finds what blocks disabled people on a web page, asks an AI for a fix, and tests the page again in a real browser. A fix that fails goes back to the AI with the reasons. Nothing changes until a person approves it.

Live at **[rechecker-ai.vercel.app](https://rechecker-ai.vercel.app/)**. It runs on free hosting, so the first check after a quiet spell can take a minute longer.

[![A concert page with a tested fix for text that is too faint to read, beside the list of five problems found](docs/review.png)](https://rechecker-ai.vercel.app/)

## How a fix is made

1. **Open.** `Outside` fetches the page from its address, or you paste its HTML or open a file.
2. **Check.** `Checker` opens the copy in Chromium and tests it with axe-core for WCAG 2.2 A and AA. It also saves the outline a screen reader would get.
3. **Suggest.** `Fixer` sends the model one problem and the source around it, up to five places at a time. The model answers with small find-and-replace edits, so the rest of your code stays as you wrote it.
4. **Judge.** The changed page is checked again, and `Judge` compares the two. It refuses a fix if the problem is still there, a new problem appeared, text became the same color as its background, or any text, control or image went missing. No AI is involved in this step.
5. **Try again.** The reasons go back to the model, up to three tries.
6. **Approve.** A person sees the code change and what a screen reader now gets, then approves it, skips it or asks for something different.

| Folder | What it is |
| --- | --- |
| `web` | The site: React, TypeScript, Vite |
| `api` | ASP.NET Core on .NET 10, Playwright, axe-core, Microsoft.Extensions.AI |
| `api.tests` | Tests that run the real API and browser, with scripted answers in place of the model |
| `evals` | Runs a real model on made-up broken pages and measures it |

## Run it

You need the .NET 10 SDK and Node 22.

```sh
dotnet build api
dotnet api/bin/Debug/net10.0/Recheck.Api.dll install-browser   # once; asks for admin rights on Linux

export AI__Endpoint="https://..."   # any host that speaks the OpenAI format
export AI__Model="..."
export AI__Key="..."                # keep this out of the code
PORT=5080 dotnet run --no-launch-profile --project api

# In a second terminal
npm ci --prefix web && npm run dev --prefix web
```

Without the `AI__` settings, checking still works and fixing is switched off. A model on your own computer works too: start `llama-server` and use `http://127.0.0.1:8080/v1`.

Tests: `dotnet test api.tests` and `npm test --prefix web`.

## Measure it

```sh
dotnet run --project evals -- score   # evals/pages, results in evals/results and web/src/data/score.json
dotnet run --project evals -- demo    # records the examples the site shows
```

axe only asks whether a name exists, so a button called "button" passes. `evals/expected.json` holds a stricter test for each problem: whether the name says the right thing. These were written before the first run. One was corrected afterwards because it looked for a list term in a way the browser doesn't support. The prompt was adjusted only on the pages in `evals/demo`, never on the scored ones.

Results with Qwen3.5 9B (4-bit), a small open model run on a 4-core computer with no graphics card, on 27 December 2026. No person helped.

| | Problems | Share |
| --- | --- | --- |
| Fixed on the first try | 33 of 42 | 79% |
| Fixed after the reasons went back to the AI | 42 of 42 | 100% |
| Also passes the stricter test | 41 of 42 | 98% |

The first try alone would have left 9 problems broken or broken something new. Every page, answer and refusal is in `evals/results`.

The pages are small and made up, so real sites will be harder. On pages over 8,000 characters the model sees only the parts with the problem, and may fix some of the places at a time. That path is tested but not scored yet. Finished pages are skipped, so delete a model's folder in `evals/results` to run it again.

## Safety

Pages come from strangers. Their scripts never run, and the browser itself can't reach any network. Pages and their style sheets come through `Outside`, which refuses any address inside a private network. It checks the exact IP it is about to connect to, so redirects and changing DNS answers can't get around it. The text of a page could try to give the model orders, so `Judge` also refuses any fix that adds a script, an event handler or an embedded page. Each visitor gets 20 requests a minute.

## Use it from a coding assistant

The API is also an MCP server at `/mcp`, with two tools: `check_page` and `test_fix`. The assistant brings its own model, so these need no AI key.

## Put it online

- **API:** any host that runs Docker. Set `AI__Endpoint`, `AI__Model` and `AI__Key` in the host's settings. The image is tuned for a host with 512 MB of memory. Run it behind a proxy, as such hosts do, because it trusts the visitor address the proxy sends.
- **Site:** any static host, with `web` as its root folder. Put the API's address in `web/vercel.json`.

## Limits

Automatic checks miss many barriers. A page that passes still needs trying with a keyboard and a screen reader. Pages that build themselves with scripts, and pages behind a sign-in, can't be checked. Pictures don't load, so contrast over a picture isn't checked, and pasted HTML is checked without its outside style sheets.
