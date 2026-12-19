const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const os = require("node:os");
const { spawnSync } = require("node:child_process");
const root = path.resolve(__dirname, "..");
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "db-bundle-"));
try {
  for (const file of ["src", "types", "tools", "build", "mod.json", "webpack.config.js",
                      "package.json", "package-lock.json", "tsconfig.json"])
    fs.cpSync(path.join(root, file), path.join(tmp, file), { recursive: true });
  function check(expected) {
    const result = spawnSync(process.execPath, ["tools/bundle-check.cjs"], { cwd: tmp, encoding: "utf8" });
    assert.equal(result.status, expected, result.stderr);
  }
  check(0);
  for (const name of ["src/index.tsx", "build/DynamicBoard.css", "build/DynamicBoard.mjs"]) {
    const file = path.join(tmp, name);
    const original = fs.readFileSync(file);
    fs.appendFileSync(file, "/* changed */");
    check(1);
    fs.writeFileSync(file, original);
    check(0);
  }
  fs.unlinkSync(path.join(tmp, "build/DynamicBoard.css"));
  check(1);
  console.log("Verified current, stale, modified, restored and missing UI bundles.");
} finally {
  fs.rmSync(tmp, { recursive: true, force: true });
}
