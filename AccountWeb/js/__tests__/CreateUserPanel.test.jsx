import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import CreateUserPanel, { validate } from "../CreateUserPanel.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

const base = { username: "alice", nickname: "Ali", email: "", password: "Abcd1234", confirm: "Abcd1234" };

describe("validate", () => {
  it.each([
    [{ ...base, username: "" }, "Username, nickname and password are required."],
    [{ ...base, password: "" }, "Username, nickname and password are required."],
    [{ ...base, username: "_a" }, "Username must start with a letter or digit."],
    [{ ...base, nickname: "a b" }, "Nickname can only contain A-Z and 0-9."],
    [{ ...base, nickname: "alice" }, "Nickname and username cannot be equal."],
    [{ ...base, confirm: "x" }, "Passwords do not match."],
    [base, null],
  ])("validates %#", (form, expected) => {
    expect(validate(form)).toBe(expected);
  });
});

async function fill(user, form = base) {
  await user.type(screen.getByLabelText("Username"), form.username);
  await user.type(screen.getByLabelText("Nickname"), form.nickname);
  await user.type(screen.getByLabelText("Password"), form.password);
  await user.type(screen.getByLabelText("Confirm password"), form.confirm);
}

describe("CreateUserPanel", () => {
  it("shows client-side validation errors without calling the API", async () => {
    const user = userEvent.setup();
    render(<CreateUserPanel />);
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(screen.getByRole("alert")).toHaveTextContent("required");
    expect(globalThis.fetch).not.toHaveBeenCalled();
  });

  it("creates a user, reports success and resets the form", async () => {
    const user = userEvent.setup();
    const onCreated = vi.fn();
    routeFetch({ "POST /api/accounts": jsonResponse({ id: 7, username: "alice" }, 201) });
    render(<CreateUserPanel onCreated={onCreated} />);
    await fill(user);
    await user.type(screen.getByLabelText("Email (optional)"), " a@b.c ");
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(await screen.findByRole("status")).toHaveTextContent('User "alice" created (id 7).');
    expect(JSON.parse(globalThis.fetch.mock.calls[0][1].body)).toEqual(
      { username: "alice", nickname: "Ali", email: "a@b.c", password: "Abcd1234" });
    expect(onCreated).toHaveBeenCalledWith(expect.objectContaining({ id: 7 }));
    expect(screen.getByLabelText("Username")).toHaveValue("");
  });

  it("works without an onCreated callback and with a custom endpoint", async () => {
    const user = userEvent.setup();
    routeFetch({ "POST /api/setup/first-account": jsonResponse({ id: 1, username: "alice" }) });
    render(<CreateUserPanel endpoint="/api/setup/first-account" title="T" description="D" submitLabel="Go" />);
    await fill(user);
    await user.click(screen.getByRole("button", { name: "Go" }));
    expect(await screen.findByRole("status")).toBeInTheDocument();
    expect(screen.getByText("T")).toBeInTheDocument();
  });

  it("shows the server error and clears the passwords", async () => {
    const user = userEvent.setup();
    routeFetch({ "POST /api/accounts": jsonResponse({ error: "Name taken" }, 409) });
    render(<CreateUserPanel />);
    await fill(user);
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Name taken");
    expect(screen.getByLabelText("Password")).toHaveValue("");
    expect(screen.getByLabelText("Username")).toHaveValue("alice");
  });

  it("falls back to a generic error message", async () => {
    const user = userEvent.setup();
    routeFetch({ "POST /api/accounts": jsonResponse(undefined, 500) });
    render(<CreateUserPanel />);
    await fill(user);
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Could not create the user (500).");
  });

  it("reports a network failure", async () => {
    const user = userEvent.setup();
    routeFetch({ "POST /api/accounts": new TypeError("x") });
    render(<CreateUserPanel />);
    await fill(user);
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Unable to reach AccountWeb.");
  });

  it("ignores submit while busy", async () => {
    const user = userEvent.setup();
    let resolve;
    routeFetch({ "POST /api/accounts": () => new Promise((r) => { resolve = r; }) });
    render(<CreateUserPanel />);
    await fill(user);
    await user.type(screen.getByLabelText("Confirm password"), "{Enter}");
    expect(await screen.findByRole("button", { name: "Creating..." })).toBeDisabled();
    await user.type(screen.getByLabelText("Confirm password"), "{Enter}");
    expect(globalThis.fetch).toHaveBeenCalledTimes(1);
    resolve(jsonResponse({ id: 1, username: "alice" }));
  });

  it("clears the form and messages", async () => {
    const user = userEvent.setup();
    render(<CreateUserPanel />);
    await user.type(screen.getByLabelText("Username"), "x");
    await user.click(screen.getByRole("button", { name: "Create user" }));
    expect(screen.getByRole("alert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Clear" }));
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Username")).toHaveValue("");
  });
});
