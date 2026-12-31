const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");

const root = path.resolve(__dirname, "..");
const assetsDir = path.join(root, "assets");
const svgPath = path.join(assetsDir, "deskchat.svg");
const icoPath = path.join(assetsDir, "deskchat.ico");
const tmpDir = path.join(assetsDir, "_tmp_icons");
fs.mkdirSync(tmpDir, { recursive: true });

const edgeExe = "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe";
const svgContent = fs.readFileSync(svgPath, "utf8");
const sizes = [16, 24, 32, 48, 64, 128, 256];

const pngBuffers = [];

for (const size of sizes) {
  const htmlPath = path.join(tmpDir, `icon_${size}.html`);
  const pngPath = path.join(tmpDir, `icon_${size}.png`);

  // Render exact viewport size with transparent background
  const sizedSvg = svgContent
    .replace(/width="256"/, `width="${size}"`)
    .replace(/height="256"/, `height="${size}"`);

  const html = `<!doctype html>
<html>
<head>
<meta charset="utf-8">
<style>
  html, body {
    margin: 0;
    padding: 0;
    width: ${size}px;
    height: ${size}px;
    overflow: hidden;
    background: transparent;
  }
  svg {
    display: block;
    width: ${size}px;
    height: ${size}px;
  }
</style>
</head>
<body>${sizedSvg}</body>
</html>`;

  fs.writeFileSync(htmlPath, html, "utf8");

  const fileUrl = "file:///" + htmlPath.replace(/\\/g, "/");
  execFileSync(edgeExe, [
    "--headless=new",
    "--disable-gpu",
    "--hide-scrollbars",
    "--force-device-scale-factor=1",
    "--default-background-color=00000000",
    `--window-size=${size},${size}`,
    `--screenshot=${pngPath}`,
    fileUrl,
  ], { stdio: "pipe" });

  const buf = fs.readFileSync(pngPath);
  pngBuffers.push({ size, buf });
}

// Keep 256px PNG preview in assets
fs.copyFileSync(path.join(tmpDir, "icon_256.png"), path.join(assetsDir, "deskchat_256.png"));

// Build multi-resolution ICO containing PNG frames (Windows Vista+ format)
const count = pngBuffers.length;
const header = Buffer.alloc(6);
header.writeUInt16LE(0, 0); // reserved
header.writeUInt16LE(1, 2); // type: 1 = ICO
header.writeUInt16LE(count, 4);

const entries = [];
let offset = 6 + count * 16;

for (const { size, buf } of pngBuffers) {
  const entry = Buffer.alloc(16);
  entry.writeUInt8(size >= 256 ? 0 : size, 0); // width (0 = 256)
  entry.writeUInt8(size >= 256 ? 0 : size, 1); // height (0 = 256)
  entry.writeUInt8(0, 2); // color palette
  entry.writeUInt8(0, 3); // reserved
  entry.writeUInt16LE(1, 4); // color planes
  entry.writeUInt16LE(32, 6); // bits per pixel
  entry.writeUInt32LE(buf.length, 8); // image size
  entry.writeUInt32LE(offset, 12); // offset
  entries.push(entry);
  offset += buf.length;
}

const ico = Buffer.concat([header, ...entries, ...pngBuffers.map((p) => p.buf)]);
fs.writeFileSync(icoPath, ico);

// Cleanup temp files
fs.rmSync(tmpDir, { recursive: true, force: true });
console.log(`Generated ${icoPath} (${ico.length} bytes) with sizes: ${sizes.join(", ")}`);
