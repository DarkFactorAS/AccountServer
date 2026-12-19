import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import App from "../App.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";
import { stubMatchMedia } from "./setup.js";

const anon = { "GET /api/auth/me": jsonResponse({}, 401) };

describe("App", () => {
  it("shows a loading state first", async () => {
    routeFetch({ ...anon, "GET /api/setup/status": jsonResponse({ setupMode: false }) });
    render(<App />);
    expect(screen.getByRole("status")).toHaveTextContent("Loading...");
    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
  });

  it.each([
    ["non-ok", jsonResponse({}, 500)],
    ["network failure", new TypeError("x")],
  ])("shows the login page when setup status fails (%s)", async (_n, res) => {
    routeFetch({ ...anon, "GET /api/setup/status": res });
    render(<App />);
    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
  });

  it("shows the setup page in setup mode", async () => {
    routeFetch({ ...anon, "GET /api/setup/status": jsonResponse({ setupMode: true, configFile: "c.json" }) });
    render(<App />);
    expect(await screen.findByText("First-run setup")).toBeInTheDocument();
  });

  it("changes the theme from the login page", async () => {
    stubMatchMedia(true);
    routeFetch({ ...anon, "GET /api/setup/status": jsonResponse({ setupMode: false }) });
    render(<App />);
    await screen.findByRole("heading", { name: "Sign in" });
    expect(document.documentElement).toHaveClass("dark");
    await userEvent.selectOptions(screen.getByLabelText("Theme"), "light");
    expect(document.documentElement).not.toHaveClass("dark");
    expect(localStorage.getItem("accountweb.theme")).toBe("light");
  });

  it("signs in and shows the dashboard, then logs out", async () => {
    const user = userEvent.setup();
    routeFetch({
      ...anon,
      "GET /api/setup/status": jsonResponse({ setupMode: false }),
      "POST /api/auth/login": jsonResponse({ username: "alice" }),
      "GET /api/accounts": jsonResponse([]),
      "POST /api/auth/logout": jsonResponse({}),
    });
    render(<App />);
    await user.type(await screen.findByLabelText("Username"), "alice");
    await user.type(screen.getByLabelText("Password"), "pw");
    await user.click(screen.getByRole("button", { name: "Sign in" }));
    expect(await screen.findByText("alice")).toBeInTheDocument();
    expect(screen.getByText(/Signed in as/)).toBeInTheDocument();
    expect(await screen.findByText("No users yet.")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Log out" }));
    expect(await screen.findByRole("heading", { name: "Sign in" })).toBeInTheDocument();
  });

  it("reloads the user list after creating a user", async () => {
    const user = userEvent.setup();
    routeFetch({
      "GET /api/auth/me": jsonResponse({}), // no username
      "GET /api/accounts": jsonResponse([]),
      "POST /api/accounts": jsonResponse({ id: 3, username: "carol" }),
    });
    render(<App />);
    expect(await screen.findByText("No users yet.")).toBeInTheDocument();
    expect(screen.queryByText(/Signed in as/)).not.toBeInTheDocument();
    const listCalls = () => globalThis.fetch.mock.calls.filter(([u]) => String(u).startsWith("/api/accounts?")).length;
    const before = listCalls();
    await user.type(screen.getByLabelText("Username"), "carol");
    await user.type(screen.getByLabelText("Nickname"), "Caz");
    await user.type(screen.getByLabelText("Password"), "Abcd1234");
    await user.type(screen.getByLabelText("Confirm password"), "Abcd1234");
    await user.click(screen.getByRole("button", { name: "Create user" }));
    await screen.findByText(/created/);
    await vi.waitFor(() => expect(listCalls()).toBe(before + 1));
  });
});
