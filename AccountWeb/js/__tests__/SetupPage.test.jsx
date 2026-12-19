import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import SetupPage from "../SetupPage.jsx";
import { jsonResponse, routeFetch } from "./helpers.js";

describe("SetupPage", () => {
  it("shows the first-account form and theme toggle", async () => {
    const onThemeChange = vi.fn();
    render(<SetupPage theme="light" onThemeChange={onThemeChange} configFile="appsettings.json" />);
    expect(screen.getByText("First-run setup")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Create first account" })).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText("Theme"), "dark");
    expect(onThemeChange).toHaveBeenCalledWith("dark");
  });

  it("shows the config snippet after creating the account", async () => {
    const user = userEvent.setup();
    routeFetch({ "POST /api/setup/first-account": jsonResponse({ id: 1, username: "root1" }) });
    render(<SetupPage theme="light" onThemeChange={() => {}} configFile="appsettings.json" />);
    await user.type(screen.getByLabelText("Username"), "root1");
    await user.type(screen.getByLabelText("Nickname"), "Root");
    await user.type(screen.getByLabelText("Password"), "Abcd1234");
    await user.type(screen.getByLabelText("Confirm password"), "Abcd1234");
    await user.click(screen.getByRole("button", { name: "Create first account" }));
    expect(await screen.findByText('"AdminUsers": ["root1"]')).toBeInTheDocument();
    expect(screen.getByText("appsettings.json")).toBeInTheDocument();
  });
});
