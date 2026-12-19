import { render, renderHook, screen, waitFor, act } from "@testing-library/react";
import { AuthProvider, UNAUTHORIZED_EVENT, apiFetch, errorMessage, useAuth } from "../auth.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

const wrapper = ({ children }) => <AuthProvider>{children}</AuthProvider>;

describe("apiFetch", () => {
  it("sends same-origin credentials and returns the response", async () => {
    const res = jsonResponse({}, 200);
    globalThis.fetch.mockResolvedValue(res);
    expect(await apiFetch("/api/accounts", { method: "POST" })).toBe(res);
    expect(globalThis.fetch).toHaveBeenCalledWith("/api/accounts", { credentials: "same-origin", method: "POST" });
  });

  it.each([401, 403])("dispatches the unauthorized event on %i", async (status) => {
    globalThis.fetch.mockResolvedValue(jsonResponse({}, status));
    const handler = vi.fn();
    window.addEventListener(UNAUTHORIZED_EVENT, handler);
    await apiFetch("/api/accounts");
    window.removeEventListener(UNAUTHORIZED_EVENT, handler);
    expect(handler).toHaveBeenCalledTimes(1);
  });

  it("does not dispatch for /api/auth/ urls", async () => {
    globalThis.fetch.mockResolvedValue(jsonResponse({}, 401));
    const handler = vi.fn();
    window.addEventListener(UNAUTHORIZED_EVENT, handler);
    await apiFetch("/api/auth/me");
    window.removeEventListener(UNAUTHORIZED_EVENT, handler);
    expect(handler).not.toHaveBeenCalled();
  });
});

describe("errorMessage", () => {
  it("uses the server error, else the fallback", async () => {
    expect(await errorMessage(jsonResponse({ error: "Bad" }, 400), "fb")).toBe("Bad");
    expect(await errorMessage(jsonResponse({}, 400), "fb")).toBe("fb");
    expect(await errorMessage(jsonResponse(undefined, 500), "fb")).toBe("fb");
  });
});

describe("AuthProvider", () => {
  it("starts loading, then authenticated", async () => {
    routeFetch({ "GET /api/auth/me": jsonResponse({ username: "alice" }) });
    const { result } = renderHook(() => useAuth(), { wrapper });
    expect(result.current.status).toBe("loading");
    await waitFor(() => expect(result.current.status).toBe("authenticated"));
    expect(result.current.username).toBe("alice");
  });

  it("handles a missing username in the session", async () => {
    routeFetch({ "GET /api/auth/me": jsonResponse({}) });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("authenticated"));
    expect(result.current.username).toBeNull();
  });

  it("is anonymous on a non-ok response", async () => {
    routeFetch({ "GET /api/auth/me": jsonResponse({}, 401) });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
  });

  it("is anonymous on a network failure", async () => {
    routeFetch({ "GET /api/auth/me": new Error("down") });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
  });

  it("ignores results after unmount", async () => {
    let resolve;
    globalThis.fetch.mockReturnValue(new Promise((r) => { resolve = r; }));
    const { unmount } = renderHook(() => useAuth(), { wrapper });
    unmount();
    await act(async () => resolve(jsonResponse({ username: "x" })));
  });

  it("ignores network failures after unmount", async () => {
    let reject;
    globalThis.fetch.mockReturnValue(new Promise((_, r) => { reject = r; }));
    const { unmount } = renderHook(() => useAuth(), { wrapper });
    unmount();
    await act(async () => reject(new Error("late")));
  });

  it("logs in successfully", async () => {
    routeFetch({
      "GET /api/auth/me": jsonResponse({}, 401),
      "POST /api/auth/login": jsonResponse({ username: "Alice" }),
    });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
    await act(() => result.current.login("alice", "pw"));
    expect(result.current).toMatchObject({ status: "authenticated", username: "Alice" });
    const call = globalThis.fetch.mock.calls.find(([u]) => u === "/api/auth/login");
    expect(JSON.parse(call[1].body)).toEqual({ username: "alice", password: "pw" });
  });

  it("falls back to the typed username on login", async () => {
    routeFetch({
      "GET /api/auth/me": jsonResponse({}, 401),
      "POST /api/auth/login": jsonResponse({}),
    });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
    await act(() => result.current.login("bob", "pw"));
    expect(result.current.username).toBe("bob");
  });

  it("throws the server message when login is refused", async () => {
    routeFetch({
      "GET /api/auth/me": jsonResponse({}, 401),
      "POST /api/auth/login": jsonResponse({ error: "Nope" }, 401),
    });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
    await expect(result.current.login("a", "b")).rejects.toThrow("Nope");
  });

  it("uses a fallback message when the refusal has no body", async () => {
    routeFetch({
      "GET /api/auth/me": jsonResponse({}, 401),
      "POST /api/auth/login": jsonResponse(undefined, 500),
    });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("anonymous"));
    await expect(result.current.login("a", "b")).rejects.toThrow("Login failed (500)");
  });

  it("logs out, also when the request fails", async () => {
    routeFetch({
      "GET /api/auth/me": jsonResponse({ username: "a" }),
      "POST /api/auth/logout": jsonResponse({}),
    });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe("authenticated"));
    await act(() => result.current.logout());
    expect(result.current.status).toBe("anonymous");

    routeFetch({
      "GET /api/auth/me": jsonResponse({ username: "a" }),
      "POST /api/auth/logout": new Error("down"),
    });
    const second = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(second.result.current.status).toBe("authenticated"));
    await act(async () => { await second.result.current.logout().catch(() => {}); });
    expect(second.result.current.status).toBe("anonymous");
  });

  it("becomes anonymous when the unauthorized event fires", async () => {
    routeFetch({ "GET /api/auth/me": jsonResponse({ username: "a" }) });
    function Probe() { return <p>{useAuth().status}</p>; }
    render(<AuthProvider><Probe /></AuthProvider>);
    await screen.findByText("authenticated");
    act(() => { window.dispatchEvent(new Event(UNAUTHORIZED_EVENT)); });
    expect(screen.getByText("anonymous")).toBeInTheDocument();
  });

  it("default context is loading without a provider", async () => {
    const { result } = renderHook(() => useAuth());
    expect(result.current.status).toBe("loading");
    await result.current.login();
    await result.current.logout();
  });
});
