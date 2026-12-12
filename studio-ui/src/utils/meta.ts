import type { PrenaWidgetMeta } from "../bridge/types";

export function parseWidgetMeta(html: string): PrenaWidgetMeta | undefined {
  const m = html.match(/<!--\s*prena:meta=(\{[\s\S]*?\})\s*-->/i);
  if (m && m[1]) {
    try {
      return JSON.parse(m[1]) as PrenaWidgetMeta;
    } catch {
      // ignore malformed JSON
    }
  }
  const t = html.match(/<!--\s*prena:title=([\s\S]*?)\s*-->/i);
  if (t && t[1]) {
    return { v: 1, title: t[1].trim() };
  }
  return undefined;
}

export function stripPrenaHeader(html: string): string {
  return html
    .replace(/^\s*<!--\s*prena:meta=\{[\s\S]*?\}\s*-->\s*\r?\n?/i, "")
    .replace(/^\s*<!--\s*prena:title=[\s\S]*?\s*-->\s*\r?\n?/i, "");
}

export function attachPrenaMeta(html: string, title: string, templateId?: string): string {
  const clean = stripPrenaHeader(html);
  const meta: PrenaWidgetMeta = {
    v: 2,
    title: title.trim() || "互动课件",
    ...(templateId ? { templateId } : {}),
  };
  return `<!--prena:meta=${JSON.stringify(meta)}-->\n<!--prena:title=${meta.title}-->\n${clean}`;
}
