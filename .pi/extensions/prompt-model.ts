/**
 * Prompt-model extension: selects a model/thinking level from the frontmatter of a
 * prompt template before it expands.
 *
 * Add to a template in `.pi/prompts/*.md`:
 *   model: openrouter/anthropic/claude-opus-latest   # exact provider/id as in `pi --list-models`
 *   thinking: high                                   # optional, see pi /model levels
 *
 * Typing `/plan` or `/slice 03` then switches the session model first and returns
 * `{ action: "continue" }` so the template still expands normally.
 * Has no runtime pi imports (only `import type`) so the pure logic can be tested under plain Node.
 */

import type { ExtensionAPI } from "@earendil-works/pi-coding-agent";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";

export interface PromptRoute {
  model: string;
  thinking?: string;
}

/** Parse frontmatter `model:` and `thinking:` from template markdown. */
export function parsePromptRoute(raw: string): PromptRoute | undefined {
  const fm = raw.match(/^---\r?\n([\s\S]*?)\r?\n---/);
  if (!fm) return undefined;
  const model = fm[1].match(/^model:\s*(\S+)/m)?.[1];
  if (!model) return undefined;
  const thinking = fm[1].match(/^thinking:\s*(\S+)/m)?.[1];
  return { model, thinking };
}

/** Split "provider/id" (ids may contain further slashes, e.g. OpenRouter). */
export function splitModelRef(ref: string): { provider: string; id: string } | undefined {
  const i = ref.indexOf("/");
  if (i <= 0 || i === ref.length - 1) return undefined;
  return { provider: ref.slice(0, i), id: ref.slice(i + 1) };
}

/** Extract the template command name from raw input like "/slice 03" or "/plan". */
export function commandName(text: string): string | undefined {
  return text.match(/^\/([\w-]+)(?:\s|$)/)?.[1];
}

export function loadPromptRoutes(cwd: string): Record<string, PromptRoute> {
  const routes: Record<string, PromptRoute> = {};
  const dir = join(cwd, ".pi", "prompts");
  let files: string[] = [];
  try {
    files = readdirSync(dir).filter((f) => f.endsWith(".md"));
  } catch {
    return routes;
  }
  for (const f of files) {
    let route: PromptRoute | undefined;
    try {
      route = parsePromptRoute(readFileSync(join(dir, f), "utf8"));
    } catch {
      continue;
    }
    if (route) routes[f.replace(/\.md$/, "")] = route;
  }
  return routes;
}

const THINKING_LEVELS = ["off", "minimal", "low", "medium", "high", "xhigh", "max"] as const;

export default function promptModelExtension(pi: ExtensionAPI) {
  let routes: Record<string, PromptRoute> = {};

  pi.on("session_start", async (_event, ctx) => {
    routes = loadPromptRoutes(ctx.cwd);
  });

  pi.on("input", async (event, ctx) => {
    if (event.source === "extension") return { action: "continue" };
    if (Object.keys(routes).length === 0) routes = loadPromptRoutes(ctx.cwd);
    const name = commandName(event.text);
    const route = name ? routes[name] : undefined;
    if (!route) return { action: "continue" };

    const ref = splitModelRef(route.model);
    const model = ref ? ctx.modelRegistry.find(ref.provider, ref.id) : undefined;
    if (!model) {
      ctx.ui.notify(`prompt-model: unknown model "${route.model}" for /${name}`, "warning");
      return { action: "continue" };
    }

    const switched = await pi.setModel(model);
    if (!switched) {
      ctx.ui.notify(`prompt-model: no credentials for ${route.model}`, "warning");
      return { action: "continue" };
    }

    if (route.thinking && (THINKING_LEVELS as readonly string[]).includes(route.thinking)) {
      pi.setThinkingLevel(route.thinking as (typeof THINKING_LEVELS)[number]);
    }

    return { action: "continue" };
  });
}
