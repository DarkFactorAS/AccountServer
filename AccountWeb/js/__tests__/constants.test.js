import { PASSWORD_HINT, USER_FLAGS, passwordProblem } from "../constants.js";

describe("constants", () => {
  it("describes the password rule", () => {
    expect(PASSWORD_HINT).toBe("8-20 characters: A-Z, 0-9 and %*()");
  });

  it("defines distinct flag bits", () => {
    expect(USER_FLAGS.map((f) => f.bit)).toEqual([1, 2, 4, 8]);
  });

  it.each([
    ["short", "short", "Password must be between 8 and 20 characters long."],
    ["too long", "a".repeat(21), "Password must be between 8 and 20 characters long."],
    ["bad chars", "abcdefg!1", "Password can only contain A-Z, 0-9 and %*()."],
    ["mismatch", "abcdefg1", "Passwords do not match."],
  ])("rejects %s", (_n, pwd, message) => {
    const confirm = _n === "mismatch" ? "other" : pwd;
    expect(passwordProblem(pwd, confirm)).toBe(message);
  });

  it("accepts a valid password", () => {
    expect(passwordProblem("Abcd12%*()", "Abcd12%*()")).toBeNull();
  });
});
