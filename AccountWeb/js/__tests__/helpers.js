// Builds a minimal fetch Response stand-in.
export function jsonResponse(body, status = 200) {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => {
      if (body === undefined) throw new Error("no body");
      return body;
    },
  };
}

// Routes mocked fetch calls: handlers is { "METHOD /path-prefix": response | fn }.
export function routeFetch(handlers) {
  globalThis.fetch.mockImplementation(async (url, options = {}) => {
    const key = `${options.method ?? "GET"} ${String(url).split("?")[0]}`;
    const handler = handlers[key];
    if (handler === undefined) throw new Error(`Unmocked fetch: ${key}`);
    if (handler instanceof Error) throw handler;
    return typeof handler === "function" ? handler(url, options) : handler;
  });
}
