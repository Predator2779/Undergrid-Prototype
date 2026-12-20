const { createReadStream, readFileSync, statSync } = require("node:fs");
const http = require("node:http");
const path = require("node:path");

const build = process.argv[2];
if (!build) {
  console.error("Usage: node Tools/Performance/serve.cjs <build directory> [port]");
  process.exit(1);
}
const root = path.resolve(build);
const port = Number(process.argv[3] ?? 18176);
const capture = readFileSync(path.join(__dirname, "capture.js"));
const html = readFileSync(path.join(root, "index.html"), "utf8");
if (!/<\/head>/i.test(html)) throw new Error("The local WebGL template has no closing head tag.");
const page = html.replace(/<\/head>/i, '<script src="/undergrid-perf.js"></script></head>');
const types = new Map([
  [".js", "text/javascript"], [".json", "application/json"],
  [".wasm", "application/wasm"], [".html", "text/html; charset=utf-8"],
  [".css", "text/css"], [".png", "image/png"], [".ico", "image/x-icon"]
]);

const server = http.createServer((request, response) => {
  try {
    const url = new URL(request.url, "http://127.0.0.1");
    if (url.pathname === "/undergrid-perf.js") {
      response.writeHead(200, { "Content-Type": "text/javascript; charset=utf-8" }).end(capture);
      return;
    }
    if (url.pathname === "/" || url.pathname === "/index.html") {
      response.writeHead(200, { "Content-Type": "text/html; charset=utf-8" }).end(page);
      return;
    }

    const file = path.resolve(root, "." + decodeURIComponent(url.pathname));
    const relative = path.relative(root, file);
    if (path.isAbsolute(relative) || relative === ".." || relative.startsWith(".." + path.sep) ||
        !statSync(file, { throwIfNoEntry: false })?.isFile()) {
      response.writeHead(404).end();
      return;
    }

    const compression = path.extname(file);
    const encoded = compression === ".gz" || compression === ".br";
    const extension = path.extname(encoded ? file.slice(0, -compression.length) : file);
    response.setHeader("Content-Type", types.get(extension) ?? "application/octet-stream");
    if (encoded) response.setHeader("Content-Encoding", compression === ".br" ? "br" : "gzip");
    const stream = createReadStream(file);
    stream.on("error", () => response.destroy());
    stream.pipe(response);
  } catch {
    response.writeHead(400).end();
  }
});
server.listen(port, "127.0.0.1", () => console.log("http://127.0.0.1:" + server.address().port));
