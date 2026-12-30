import { beforeEach, describe, expect, it, vi } from "vitest";
import ptBr from "./locales/pt-BR.json";
import pt from "./locales/pt.json";
import type { I18n, ILanguage } from "@vc-frontend/core";

const { registerLocaleLoader, globals } = vi.hoisted(() => ({
  registerLocaleLoader: vi.fn(),
  // The storefront's own i18n, which loadLocales fills right away for the current locale.
  globals: { i18n: { global: { locale: "en-US", getLocaleMessage: () => ({}), setLocaleMessage: () => undefined } } },
}));

vi.mock("@vc-frontend/core", () => ({ registerLocaleLoader, globals }));

import { loadLocales } from "./i18n";

function createI18n(): { i18n: I18n; messages: Record<string, Record<string, unknown>> } {
  const messages: Record<string, Record<string, unknown>> = {};
  const i18n = {
    global: {
      getLocaleMessage: (name: string) => messages[name] ?? {},
      setLocaleMessage: (name: string, value: Record<string, unknown>) => {
        messages[name] = value;
      },
    },
  } as unknown as I18n;
  return { i18n, messages };
}

async function loadFor(cultureName: string): Promise<Record<string, Record<string, unknown>>> {
  loadLocales();
  const loader = registerLocaleLoader.mock.calls.at(-1)?.[1] as (i18n: I18n, language: ILanguage) => Promise<void>;
  const { i18n, messages } = createI18n();
  await loader(i18n, { cultureName, twoLetterLanguageName: cultureName.slice(0, 2) } as ILanguage);
  return messages;
}

describe("loadLocales", () => {
  beforeEach(() => {
    registerLocaleLoader.mockClear();
  });

  it("merges a culture's own file under the language key", async () => {
    const messages = await loadFor("pt-BR");

    expect(messages.pt).toEqual(ptBr);
    expect(messages.en).toBeDefined();
  });

  it("merges the language file for a culture without its own file", async () => {
    const messages = await loadFor("pt-PT");

    expect(messages.pt).toEqual(pt);
  });

  it("merges only English for an English culture", async () => {
    const messages = await loadFor("en-US");

    expect(Object.keys(messages)).toEqual(["en"]);
  });
});
