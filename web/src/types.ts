// These match the records in api/PageReport.cs, api/Edit.cs and api/Fixer.cs.
export interface Element { selector: string; html: string; problem: string }
export interface Issue { rule: string; help: string; impact: string; wcag: string[]; elements: Element[] }
export interface Report { issues: Issue[]; outline: string; facts: { text: string; scripts: number; outsideStyles: number } }
export interface Edit { find: string; replace: string }
export interface Attempt {
  number: number; explanation: string; edits: Edit[]; hidesMore: boolean; refused: string[]; passed: boolean;
  html: string | null; report: Report | null;
}
/** The attempts at one problem, and how the page sounded when they were made. */
export interface Suggestion { attempts: Attempt[]; outline: string }
export interface Recording { model: string; date: string; html: string; report: Report; fixes: Record<string, Attempt[]> }
