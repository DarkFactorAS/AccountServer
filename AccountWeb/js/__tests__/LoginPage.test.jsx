import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import LoginPage from "../LoginPage.jsx";
import { AuthProvider } from "../auth.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

async function setup(handlers = {}) {
  routeFetch({ "GET /api/auth/me": jsonResponse({}, 401), ...handlers });
  const onThemeChange = vi.fn();
  render(<AuthProvider><LoginPage theme="system" onThemeChange={onThemeChange} /></AuthProvider>);
  return { onThemeChange, user: userEvent.setup() };
}

describe("LoginPage", () => {
  it("disables submit until both fields are filled", async () => {
    const { user } = await setup();
    const submit = screen.getByRole("button", { name: "Sign in" });
    expect(submit).toBeDisabled();
    await user.type(screen.getByLabelText("Username"), "  alice ");
    expect(submit).toBeDisabled();
    await user.type(screen.getByLabelText("Password"), "pw");
    expect(submit).toBeEnabled();
  });

  it("submits trimmed credentials", async () => {
    const { user } = await setup({ "POST /api/auth/login": jsonResponse({ username: "alice" }) });
    await user.type(screen.getByLabelText("Username"), " alice ");
    await user.type(screen.getByLabelText("Password"), "pw");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    const call = globalThis.fetch.mock.calls.find(([u]) => u === "/api/auth/login");
    expect(JSON.parse(call[1].body)).toEqual({ username: "alice", password: "pw" });
  });

  it("shows the error and clears the password when refused", async () => {
    const { user } = await setup({ "POST /api/auth/login": jsonResponse({ error: "Invalid login" }, 401) });
    await user.type(screen.getByLabelText("Username"), "alice");
    await user.type(screen.getByLabelText("Password"), "pw");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Invalid login");
    expect(screen.getByLabelText("Password")).toHaveValue("");
  });

  it("shows an error on network failure", async () => {
    const { user } = await setup({ "POST /api/auth/login": new TypeError("Failed to fetch") });
    await user.type(screen.getByLabelText("Username"), "alice");
    await user.type(screen.getByLabelText("Password"), "pw");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Failed to fetch");
  });

  it("shows a busy state and ignores a second submit", async () => {
    let resolve;
    const { user } = await setup({ "POST /api/auth/login": () => new Promise((r) => { resolve = r; }) });
    await user.type(screen.getByLabelText("Username"), "alice");
    await user.type(screen.getByLabelText("Password"), "pw");
    await user.type(screen.getByLabelText("Password"), "{Enter}");
    expect(await screen.findByRole("button", { name: "Signing in..." })).toBeDisabled();
    await user.type(screen.getByLabelText("Password"), "{Enter}");
    expect(globalThis.fetch.mock.calls.filter(([u]) => u === "/api/auth/login")).toHaveLength(1);
    resolve(jsonResponse({ username: "alice" }));
  });

  it("forwards theme changes", async () => {
    const { user, onThemeChange } = await setup();
    await user.selectOptions(screen.getByLabelText("Theme"), "dark");
    expect(onThemeChange).toHaveBeenCalledWith("dark");
  });
});
