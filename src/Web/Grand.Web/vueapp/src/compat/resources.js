/*
 * Localized strings the compat widgets show to screen readers - toast titles, close and
 * arrow buttons, the rating label. They come from Partials/JsResources through
 * window.grandRes (behaviours/js-resources.js); the fallback covers a page without it.
 */
export function res(key, fallback) {
    return window.grandRes?.[key] || fallback
}
