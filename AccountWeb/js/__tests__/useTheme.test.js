import { act, renderHook } from "@testing-library/react";
import useTheme, { THEME_STORAGE_KEY } from "../useTheme.js";
import { stubMatchMedia } from "./setup.js";

describe("useTheme", () => {
  it("defaults to system / light", () => {
    const { result } = renderHook(() => useTheme());
    expect(result.current).toMatchObject({ theme: "system", resolvedTheme: "light" });
    expect(document.documentElement).not.toHaveClass("dark");
  });

  it("follows the system preference and its changes", () => {
    const mql = stubMatchMedia(true);
    const { result } = renderHook(() => useTheme());
    expect(result.current.resolvedTheme).toBe("dark");
    expect(document.documentElement).toHaveClass("dark");
    act(() => mql.emit(false));
    expect(result.current.resolvedTheme).toBe("light");
  });

  it("reads a stored theme", () => {
    localStorage.setItem(THEME_STORAGE_KEY, "dark");
    const { result } = renderHook(() => useTheme());
    expect(result.current.theme).toBe("dark");
    expect(document.documentElement).toHaveClass("dark");
  });

  it("ignores an invalid stored theme", () => {
    localStorage.setItem(THEME_STORAGE_KEY, "purple");
    const { result } = renderHook(() => useTheme());
    expect(result.current.theme).toBe("system");
  });

  it("persists changes and rejects unknown themes", () => {
    const { result } = renderHook(() => useTheme());
    act(() => result.current.setTheme("dark"));
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe("dark");
    act(() => result.current.setTheme("nope"));
    expect(result.current.theme).toBe("dark");
  });

  it("works without matchMedia", () => {
    window.matchMedia = undefined;
    const { result } = renderHook(() => useTheme());
    expect(result.current.resolvedTheme).toBe("light");
  });

  it("survives blocked storage", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => { throw new Error("blocked"); });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => { throw new Error("blocked"); });
    const { result } = renderHook(() => useTheme());
    expect(result.current.theme).toBe("system");
    act(() => result.current.setTheme("light"));
    expect(result.current.theme).toBe("light");
  });
});
