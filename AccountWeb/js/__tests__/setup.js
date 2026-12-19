import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach, beforeEach, vi } from "vitest";

// jsdom has no matchMedia; tests can override window.matchMedia.
export function stubMatchMedia(matches = false) {
  const listeners = new Set();
  const mql = {
    matches,
    media: "(prefers-color-scheme: dark)",
    addEventListener: (_type, fn) => listeners.add(fn),
    removeEventListener: (_type, fn) => listeners.delete(fn),
    emit(value) {
      mql.matches = value;
      listeners.forEach((fn) => fn({ matches: value }));
    },
  };
  window.matchMedia = vi.fn(() => mql);
  return mql;
}

beforeEach(() => {
  globalThis.fetch = vi.fn();
  stubMatchMedia(false);
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  vi.useRealTimers();
  window.localStorage.clear();
  document.documentElement.classList.remove("dark");
});
