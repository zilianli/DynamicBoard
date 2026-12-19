const fs = require("node:fs");
const path = require("node:path");
const { createHash } = require("node:crypto");

const root = path.resolve(__dirname, "..");
const stamp = path.join(root, "build", ".ui-sha256");
const outputs = ["DynamicBoard.mjs", "DynamicBoard.css", "DynamicBoard.mjs.LICENSE.txt"];

function digest(files) {
  const hash = createHash("sha256");
  for (const file of files.sort()) {
    const data = fs.readFileSync(path.join(root, file));
    if (!data.length && file.startsWith("build/")) throw Error("Empty " + file);
    hash.update(JSON.stringify([file, data.length])).update(data);
  }
  return hash.digest("hex");
}

function inputs() {
  const files = ["mod.json", "package.json", "package-lock.json", "tsconfig.json", "webpack.config.js"];
  function visit(dir) {
    for (const entry of fs.readdirSync(path.join(root, dir), { withFileTypes: true })) {
      const name = dir + "/" + entry.name;
      if (entry.isDirectory()) visit(name);
      else files.push(name);
    }
  }
  for (const dir of ["src", "tools", "types"]) visit(dir);
  return digest(files);
}

function signature() {
  const files = outputs.map(file => "build/" + file);
  for (const file of fs.readdirSync(path.join(root, "build"))) {
    if (/\.(mjs|css|mjs\.LICENSE\.txt)$/.test(file) && !outputs.includes(file))
      throw Error("Unexpected UI bundle: " + file);
  }
  const images = path.join(root, "build", "images");
  if (fs.existsSync(images)) {
    for (const file of fs.readdirSync(images)) files.push("build/images/" + file);
  }
  return inputs() + " " + digest(files);
}

exports.BundleCheckPlugin = class BundleCheckPlugin {
  apply(compiler) {
    let start;
    compiler.hooks.beforeCompile.tap("BundleCheck", () => { start = inputs(); });
    compiler.hooks.done.tap("BundleCheck", stats => {
      if (stats.hasErrors()) return;
      const result = signature();
      if (!result.startsWith(start + " ")) throw Error("UI changed during build. Rebuild the UI.");
      fs.writeFileSync(stamp, result);
    });
  }
};

if (require.main === module) {
  try {
    if (fs.readFileSync(stamp, "utf8") !== signature()) throw Error("Stale UI bundle");
  } catch (error) {
    console.error(error.message + ". Run npm run build in DynamicBoard/UI.");
    process.exitCode = 1;
  }
}
