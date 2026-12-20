import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import UsersPanel from "../UsersPanel.jsx";
import { UNAUTHORIZED_EVENT } from "../auth.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

const users = [
  { id: 1, username: "alice", nickname: "Ali", email: "a@b.c", flags: 3, loginType: "GameCenter", numLogins: 1 },
  { id: 2, username: "bob", nickname: "Bobby", email: "", flags: 0, loginType: "Local", numLogins: 2 },
];

// Debounce is 300 ms; use real timers and findBy* (default 1 s timeout is enough).
const list = (body = users, status = 200) => ({ "GET /api/accounts": jsonResponse(body, status) });

describe("UsersPanel", () => {
  it("shows loading, then the users with flags and badges", async () => {
    routeFetch(list());
    render(<UsersPanel refreshKey={0} />);
    expect(screen.getByRole("status")).toHaveTextContent("Loading...");
    expect(await screen.findByText("alice")).toBeInTheDocument();
    expect(screen.getByText("GameCenter")).toBeInTheDocument();
    expect(screen.getByText("a@b.c")).toBeInTheDocument();
    expect(screen.getByText("id 2")).toBeInTheDocument();
    expect(globalThis.fetch.mock.calls[0][0]).toBe("/api/accounts?query=&flags=0");
  });

  it("shows an empty state", async () => {
    routeFetch(list([]));
    render(<UsersPanel refreshKey={0} />);
    expect(await screen.findByText("No users yet.")).toBeInTheDocument();
  });

  it("shows a server error and falls back to a generic one", async () => {
    routeFetch(list({ error: "Boom" }, 500));
    const { unmount } = render(<UsersPanel refreshKey={0} />);
    expect(await screen.findByRole("alert")).toHaveTextContent("Boom");
    unmount();
    routeFetch(list(undefined, 500));
    render(<UsersPanel refreshKey={0} />);
    expect(await screen.findByRole("alert")).toHaveTextContent("Could not load users (500).");
  });

  it("shows a network error", async () => {
    routeFetch({ "GET /api/accounts": new TypeError("x") });
    render(<UsersPanel refreshKey={0} />);
    expect(await screen.findByRole("alert")).toHaveTextContent("Unable to reach AccountWeb.");
  });

  it("searches with a debounce and shows 'No users match.'", async () => {
    const user = userEvent.setup();
    routeFetch(list());
    render(<UsersPanel refreshKey={0} />);
    await screen.findByText("alice");
    routeFetch(list([]));
    await user.type(screen.getByLabelText("Search users"), " zed ");
    expect(await screen.findByText("No users match.")).toBeInTheDocument();
    expect(globalThis.fetch.mock.calls.at(-1)[0]).toBe("/api/accounts?query=zed&flags=0");
  });

  it("filters by flag and clears the filter", async () => {
    const user = userEvent.setup();
    routeFetch(list());
    render(<UsersPanel refreshKey={0} />);
    await screen.findByText("alice");
    const admin = screen.getByRole("button", { name: "Admin", pressed: false });
    await user.click(admin);
    expect(screen.getByRole("button", { name: "Admin" })).toHaveAttribute("aria-pressed", "true");
    await vi.waitFor(() => expect(globalThis.fetch.mock.calls.at(-1)[0]).toBe("/api/accounts?query=&flags=1"));
    await user.click(screen.getByRole("button", { name: "Clear" }));
    expect(screen.queryByRole("button", { name: "Clear" })).not.toBeInTheDocument();
    await vi.waitFor(() => expect(globalThis.fetch.mock.calls.at(-1)[0]).toBe("/api/accounts?query=&flags=0"));
  });

  it("refreshes via the button and when refreshKey changes", async () => {
    const user = userEvent.setup();
    routeFetch(list());
    const { rerender } = render(<UsersPanel refreshKey={0} />);
    await screen.findByText("alice");
    const count = () => globalThis.fetch.mock.calls.length;
    const before = count();
    await user.click(screen.getByRole("button", { name: "Refresh" }));
    await vi.waitFor(() => expect(count()).toBe(before + 1));
    rerender(<UsersPanel refreshKey={1} />);
    await vi.waitFor(() => expect(count()).toBe(before + 2));
  });

  it("expands a user to edit and updates the list after saving", async () => {
    const user = userEvent.setup();
    routeFetch({
      ...list(),
      "PUT /api/accounts/2": jsonResponse({ ...users[1], nickname: "Robert" }),
    });
    render(<UsersPanel refreshKey={0} />);
    const row = await screen.findByRole("button", { name: /bob/ });
    expect(row).toHaveAttribute("aria-expanded", "false");
    await user.click(row);
    expect(row).toHaveAttribute("aria-expanded", "true");
    await user.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByText("Robert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Close" }));
    expect(screen.queryByRole("button", { name: "Save details" })).not.toBeInTheDocument();
    await user.click(row);
    await user.click(row);
    expect(screen.queryByRole("button", { name: "Save details" })).not.toBeInTheDocument();
  });

  it("shows the 50-result hint", async () => {
    const many = Array.from({ length: 50 }, (_, i) => ({ ...users[1], id: i + 10, username: `u${i}` }));
    routeFetch(list(many));
    render(<UsersPanel refreshKey={0} />);
    expect(await screen.findByText(/Showing the newest 50/)).toBeInTheDocument();
  });

  it("ignores a stale response when a newer search started", async () => {
    const user = userEvent.setup();
    let resolveFirst;
    globalThis.fetch.mockImplementationOnce(() => new Promise((r) => { resolveFirst = r; }));
    globalThis.fetch.mockResolvedValue(jsonResponse([users[1]]));
    render(<UsersPanel refreshKey={0} />);
    await vi.waitFor(() => expect(globalThis.fetch).toHaveBeenCalledTimes(1));
    await user.click(screen.getByRole("button", { name: "Refresh" }));
    await screen.findByText("bob");
    await act(async () => resolveFirst(jsonResponse([users[0]])));
    expect(screen.queryByText("alice")).not.toBeInTheDocument();
  });

  it("ignores a stale network failure", async () => {
    const user = userEvent.setup();
    let rejectFirst;
    globalThis.fetch.mockImplementationOnce(() => new Promise((_, r) => { rejectFirst = r; }));
    globalThis.fetch.mockResolvedValue(jsonResponse([users[1]]));
    render(<UsersPanel refreshKey={0} />);
    await vi.waitFor(() => expect(globalThis.fetch).toHaveBeenCalledTimes(1));
    await user.click(screen.getByRole("button", { name: "Refresh" }));
    await screen.findByText("bob");
    await act(async () => rejectFirst(new Error("late")));
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("dispatches the unauthorized event on 401", async () => {
    const handler = vi.fn();
    window.addEventListener(UNAUTHORIZED_EVENT, handler);
    routeFetch(list({}, 401));
    render(<UsersPanel refreshKey={0} />);
    await screen.findByRole("alert");
    window.removeEventListener(UNAUTHORIZED_EVENT, handler);
    expect(handler).toHaveBeenCalled();
  });
});
