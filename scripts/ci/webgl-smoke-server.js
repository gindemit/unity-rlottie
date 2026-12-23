const http = require("http");
const fs = require("fs");
const path = require("path");

const root = path.resolve(process.argv[2]);
const port = Number(process.argv[3] || "8900");
const mimeTypes = {
  ".css": "text/css",
  ".data": "application/octet-stream",
  ".html": "text/html",
  ".js": "application/javascript",
  ".json": "application/json",
  ".png": "image/png",
  ".wasm": "application/wasm",
};

// The plug-in checks its texture with gl.isTexture before each native upload and
// reports the upload as failed when this returns false. The Unity 2022.3 player
// itself keeps rendering normally with it.
const failNativeUploads = `<script>
for (const context of [window.WebGLRenderingContext, window.WebGL2RenderingContext]) {
  if (context) context.prototype.isTexture = () => false;
}
console.log("LottieSmokeFault: native WebGL uploads fail");
</script>`;

http.createServer((request, response) => {
  const requestUrl = new URL(request.url, "http://localhost");
  const requestedPath = decodeURIComponent(requestUrl.pathname);
  let filePath = path.resolve(root, `.${requestedPath}`);
  if (filePath !== root && !filePath.startsWith(`${root}${path.sep}`)) {
    response.writeHead(403).end();
    return;
  }
  if (fs.existsSync(filePath) && fs.statSync(filePath).isDirectory()) {
    filePath = path.join(filePath, "index.html");
  }
  fs.stat(filePath, (error, stats) => {
    if (error || !stats.isFile()) {
      response.writeHead(404).end();
      return;
    }
    let logicalPath = filePath;
    if (logicalPath.endsWith(".gz")) {
      response.setHeader("Content-Encoding", "gzip");
      logicalPath = logicalPath.slice(0, -3);
    } else if (logicalPath.endsWith(".br")) {
      response.setHeader("Content-Encoding", "br");
      logicalPath = logicalPath.slice(0, -3);
    }
    response.setHeader("Content-Type", mimeTypes[path.extname(logicalPath)] || "application/octet-stream");
    response.setHeader("Cross-Origin-Opener-Policy", "same-origin");
    response.setHeader("Cross-Origin-Embedder-Policy", "require-corp");
    if (path.extname(filePath) === ".html" &&
        requestUrl.searchParams.get("lottieFailNativeUploads") === "true") {
      const html = fs.readFileSync(filePath, "utf8");
      if (!/<head>/i.test(html)) {
        response.writeHead(500).end("No <head> to receive the upload fault.");
        return;
      }
      response.writeHead(200);
      response.end(html.replace(/<head>/i, (head) => head + failNativeUploads));
      return;
    }
    response.writeHead(200);
    fs.createReadStream(filePath).pipe(response);
  });
}).listen(port, "127.0.0.1", () => {
  console.log(`Serving ${root} at http://127.0.0.1:${port}/`);
});
