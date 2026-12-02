import { globals, registerLocaleLoader } from "@vc-frontend/core";
import type { I18n, ILanguage } from "@vc-frontend/core";

const FALLBACK_LOCALE = "en";
const LOCALE_FILES = import.meta.glob<{ default: Record<string, unknown> }>("./locales/*.json");

/** A culture with its own file ("pt-BR") loads it; any other culture loads its language's file ("pt-PT" → "pt"). */
async function loadFile(culture: string): Promise<Record<string, unknown>> {
  const load =
    LOCALE_FILES[`./locales/${culture}.json`] ?? LOCALE_FILES[`./locales/${culture.split("-")[0]}.json`];
  return load ? (await load()).default : {};
}

/**
 * Merges this plugin's messages for a culture, and the `en` fallback, into the storefront's i18n,
 * under the two-letter key, like the host's module messages.
 * setLocaleMessage on a fresh object, never mergeLocaleMessage: the host's messages can be frozen.
 */
async function mergeLocale(i18n: I18n, culture: string): Promise<void> {
  const locale = culture.split("-")[0];
  // [i18n key, file]: the fallback first, then the culture's own messages.
  const entries: [string, string][] = [[FALLBACK_LOCALE, FALLBACK_LOCALE]];
  if (locale !== FALLBACK_LOCALE) {
    entries.push([locale, culture]);
  }
  const messages = await Promise.all(entries.map(([, file]) => loadFile(file)));
  entries.forEach(([name], index) => {
    const existing = i18n.global.getLocaleMessage(name) as Record<string, unknown>;
    i18n.global.setLocaleMessage(name, { ...existing, ...messages[index] });
  });
}

/** Merges the current locale now, and again on every language switch. */
export function loadLocales(): void {
  registerLocaleLoader("plugin:product-subscription", (i18n: I18n, language: ILanguage) =>
    mergeLocale(i18n, language?.cultureName || FALLBACK_LOCALE),
  );
  const { locale } = globals.i18n.global;
  // i18n holds the full culture ("pt-BR"): its own file if the plugin has one, else the language's ("pt").
  const current = typeof locale === "object" ? locale.value : locale;
  void mergeLocale(globals.i18n, current || FALLBACK_LOCALE);
}
