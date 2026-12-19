import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import PasswordInput from "../PasswordInput.jsx";

describe("PasswordInput", () => {
  it("hides the text by default and toggles visibility", async () => {
    render(<><label htmlFor="pw">Pw</label><PasswordInput id="pw" defaultValue="secret" /></>);
    const input = screen.getByLabelText("Pw");
    expect(input).toHaveAttribute("type", "password");
    await userEvent.click(screen.getByRole("button", { name: "Show password" }));
    expect(input).toHaveAttribute("type", "text");
    await userEvent.click(screen.getByRole("button", { name: "Hide password" }));
    expect(input).toHaveAttribute("type", "password");
  });

  it("accepts a custom class name", () => {
    render(<PasswordInput id="pw" className="custom" aria-label="x" />);
    expect(screen.getByLabelText("x")).toHaveClass("custom");
  });
});
