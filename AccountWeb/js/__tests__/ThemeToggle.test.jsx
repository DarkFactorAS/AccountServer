import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import ThemeToggle from "../ThemeToggle.jsx";

describe("ThemeToggle", () => {
  it("shows the current theme and reports changes", async () => {
    const onChange = vi.fn();
    render(<ThemeToggle theme="light" onChange={onChange} />);
    const select = screen.getByLabelText("Theme");
    expect(select).toHaveValue("light");
    await userEvent.selectOptions(select, "dark");
    expect(onChange).toHaveBeenCalledWith("dark");
  });
});
