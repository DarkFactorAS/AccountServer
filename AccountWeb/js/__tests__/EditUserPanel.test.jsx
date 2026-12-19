import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import EditUserPanel from "../EditUserPanel.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

const user1 = {
  id: 5, username: "alice", nickname: "Ali", email: "a@b.c", flags: 1, loginType: "Local",
  created: "2024-01-02T03:04:05Z", lastLogin: "garbage", numLogins: 3,
};

function setup(props = {}, handlers = {}) {
  routeFetch(handlers);
  const onSaved = vi.fn();
  const onClose = vi.fn();
  render(<EditUserPanel user={user1} onSaved={onSaved} onClose={onClose} {...props} />);
  return { onSaved, onClose, u: userEvent.setup() };
}

describe("EditUserPanel", () => {
  it("shows account info with an invalid date as '-'", () => {
    setup();
    expect(screen.getByText("Local")).toBeInTheDocument();
    expect(screen.getByText("-")).toBeInTheDocument();
    expect(screen.getByText("3")).toBeInTheDocument();
    expect(screen.getByLabelText("Admin")).toBeChecked();
    expect(screen.getByLabelText("Editor")).not.toBeChecked();
  });

  it("handles a user without flags", () => {
    setup({ user: { ...user1, flags: undefined } });
    expect(screen.getByLabelText("Admin")).not.toBeChecked();
  });

  it.each([
    ["", "Nickname is required."],
    ["a b", "Nickname can only contain A-Z and 0-9."],
    ["alice", "Nickname and username cannot be equal."],
  ])("validates nickname %j", async (nick, message) => {
    const { u } = setup();
    const input = screen.getByLabelText("Nickname");
    await u.clear(input);
    if (nick) await u.type(input, nick);
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(screen.getByRole("alert")).toHaveTextContent(message);
    expect(globalThis.fetch).not.toHaveBeenCalled();
  });

  it("saves details with toggled flags", async () => {
    const updated = { ...user1, nickname: "Bob", flags: 6 };
    const { u, onSaved } = setup({}, { "PUT /api/accounts/5": jsonResponse(updated) });
    await u.clear(screen.getByLabelText("Nickname"));
    await u.type(screen.getByLabelText("Nickname"), "Bob");
    await u.click(screen.getByLabelText("Admin"));
    await u.click(screen.getByLabelText("Editor"));
    await u.click(screen.getByLabelText("Blocked"));
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByRole("status")).toHaveTextContent("Saved.");
    expect(JSON.parse(globalThis.fetch.mock.calls[0][1].body)).toEqual({ nickname: "Bob", email: "a@b.c", flags: 6 });
    expect(onSaved).toHaveBeenCalledWith(updated);
  });

  it("allows editing the email", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5": jsonResponse(user1) });
    await u.clear(screen.getByLabelText("Email"));
    await u.type(screen.getByLabelText("Email"), "n@x.y");
    await u.click(screen.getByRole("button", { name: "Save details" }));
    await screen.findByText("Saved.");
    expect(JSON.parse(globalThis.fetch.mock.calls[0][1].body).email).toBe("n@x.y");
  });

  it("shows server and fallback errors when saving details", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5": jsonResponse({ error: "Denied" }, 400) });
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Denied");
  });

  it("uses the generic message when the error has no body", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5": jsonResponse(undefined, 500) });
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Could not save (500).");
  });

  it("reports a network failure when saving details", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5": new TypeError("x") });
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Unable to reach AccountWeb.");
  });

  it("works without an onSaved callback", async () => {
    const { u } = setup({ onSaved: undefined }, { "PUT /api/accounts/5": jsonResponse(user1) });
    await u.click(screen.getByRole("button", { name: "Save details" }));
    expect(await screen.findByText("Saved.")).toBeInTheDocument();
  });

  async function typePasswords(u, a, b) {
    await u.type(screen.getByLabelText("New password"), a);
    if (b) await u.type(screen.getByLabelText("Confirm new password"), b);
    await u.click(screen.getByRole("button", { name: "Set password" }));
  }

  it("validates the new password", async () => {
    const { u } = setup();
    await typePasswords(u, "Abcd1234", "different");
    expect(screen.getByRole("alert")).toHaveTextContent("Passwords do not match.");
    expect(globalThis.fetch).not.toHaveBeenCalled();
  });

  it("sets a new password and clears the inputs", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5/password": jsonResponse({}) });
    await typePasswords(u, "Abcd1234", "Abcd1234");
    expect(await screen.findByRole("status")).toHaveTextContent("Password changed.");
    expect(screen.getByLabelText("New password")).toHaveValue("");
    expect(JSON.parse(globalThis.fetch.mock.calls[0][1].body)).toEqual({ password: "Abcd1234" });
  });

  it("shows errors when the password change fails", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5/password": jsonResponse({ error: "Weak" }, 400) });
    await typePasswords(u, "Abcd1234", "Abcd1234");
    expect(await screen.findByRole("alert")).toHaveTextContent("Weak");
  });

  it("uses the generic password error message", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5/password": jsonResponse(undefined, 500) });
    await typePasswords(u, "Abcd1234", "Abcd1234");
    expect(await screen.findByRole("alert")).toHaveTextContent("Could not set the password (500).");
  });

  it("reports a network failure when changing the password", async () => {
    const { u } = setup({}, { "PUT /api/accounts/5/password": new TypeError("x") });
    await typePasswords(u, "Abcd1234", "Abcd1234");
    expect(await screen.findByRole("alert")).toHaveTextContent("Unable to reach AccountWeb.");
  });

  it("closes", async () => {
    const { u, onClose } = setup();
    await u.click(screen.getByRole("button", { name: "Close" }));
    expect(onClose).toHaveBeenCalled();
  });
});
