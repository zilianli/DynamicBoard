// RT-03. Check JSX child nodes before Gameface turns separate text siblings into rows.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const ts = require("typescript");
const ui = path.resolve(__dirname, "..");
const cfg = ts.readConfigFile(path.join(ui, "tsconfig.json"), ts.sys.readFile);
assert(!cfg.error, "tsconfig.json");
const options = ts.parseJsonConfigFileContent(cfg.config, ts.sys, ui);
const program = ts.createProgram(options.fileNames, options.options);
const checker = program.getTypeChecker();
const scripts = program.getSourceFiles().filter(file =>
  file.fileName.startsWith(path.join(ui, "src").replace(/\\/g, "/") + "/") && file.fileName.endsWith(".tsx"));
for (const panel of ["DynamicBoardPanel", "TargetsStep", "StopsStep", "PositionStep", "StepBar", "PickStep", "StepShell", "Studio", "PreviewColumn"])
  assert(scripts.some(f => f.fileName.endsWith("/" + panel + ".tsx")), "Missing " + panel);

function walk(root, fn) {
  fn(root);
  ts.forEachChild(root, child => walk(child, fn));
}

const printable = ts.TypeFlags.StringLike | ts.TypeFlags.NumberLike | ts.TypeFlags.BigIntLike;
function mayPrint(type) {
  if (type.isUnion()) return type.types.some(mayPrint);
  // A falsy string guard such as label && <span/> resolves to "" or an element.
  return !!(type.flags & printable) && !(type.isStringLiteral() && type.value === "");
}
function audit(source, infer) {
  const errors = [];
  walk(source, node => {
    if (!(ts.isJsxElement(node) || ts.isJsxFragment(node))) return;
    let count = 0;
    for (const child of node.children) {
      if (ts.isJsxText(child)) {
        if (child.text.trim() || (child.text && !/[\n\r]/.test(child.text))) count++;
      } else if (ts.isJsxExpression(child) && child.expression && infer(child.expression)) {
        count++;
      }
    }
    if (count > 1) errors.push(path.basename(source.fileName) + ":" +
      (source.getLineAndCharacterOfPosition(node.getStart()).line + 1) + " " + node.getText().slice(0, 130));
  });
  return errors;
}
const example = ts.createSourceFile("example.tsx",
  "const el=<><span>abc{n}</span><div>{x} {y}</div><span>{x}{y}</span><button>{x+' '+y}</button></>",
  ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX);
assert.equal(audit(example, () => true).length, 3, "RT-03 test must catch all three split nodes");
for (const source of scripts) {
  assert.equal(source.parseDiagnostics.length, 0, source.fileName + " failed to parse");
  const errors = audit(source, expr => mayPrint(checker.getTypeAtLocation(expr)));
  assert.deepEqual(errors, [], "Multiple text children in Gameface\n" + errors.join("\n"));
}
console.log("RT-03 JSX text: " + scripts.length + " production TSX files passed.");

// The bridge and its server must agree in BOTH directions, including argument order.
const files = ["DynamicBoardUISystem.cs", "BoardStepBindings.cs", "EditorPreview.cs"];
const native = files.map(f => fs.readFileSync(path.resolve(ui, "../Systems", f), "utf8")).join("\n");
const expected = new Map(), actual = new Map();
const csTypes = { int: "number", float: "number", string: "string", bool: "boolean" };
for (const [match, kind, types, name] of native.matchAll(
    /(?:new\s+)?(TriggerBinding|StepTrigger|ValueBinding)(?:<([\w, ]+)>)?\(\s*(?:kGroup,\s*)?"(\w+)"/g)) {
  const key = (kind === "ValueBinding" ? "read " : "send ") + name;
  assert(!expected.has(key), "Duplicate C# binding " + match);
  expected.set(key, types ? types.split(",").map(v => csTypes[v.trim()]) : []);
}
const bindings = program.getSourceFile(path.resolve(ui, "src/bindings.ts"));
assert(bindings && expected.has("send expectStep") && expected.has("read flowJson"));
function primitive(type) {
  if (type.isUnion()) {
    const kinds = new Set(type.types.map(primitive));
    if (kinds.size === 1) return [...kinds][0];
  }
  if (type.flags & ts.TypeFlags.NumberLike) return "number";
  if (type.flags & ts.TypeFlags.StringLike) return "string";
  if (type.flags & ts.TypeFlags.BooleanLike) return "boolean";
  throw new Error("Unsupported bridge type " + checker.typeToString(type));
}
walk(bindings, node => {
  if (!ts.isCallExpression(node)) return;
  const receiver = node.expression.getText();
  if (!["trigger", "send", "bindValue"].includes(receiver)) return;
  const [, name, ...args] = node.arguments;
  if (!ts.isStringLiteral(name)) {
    assert.equal(node.getText(), "send(group,action,...args)");
    return;
  }
  const key = (receiver === "bindValue" ? "read " : "send ") + name.text;
  const types = receiver === "bindValue" ? [node.typeArguments[0].getText()] :
    args.map(arg => primitive(checker.getTypeAtLocation(arg)));
  assert(!actual.has(key), "Duplicate TS binding " + key);
  actual.set(key, types);
});
for (const key of new Set([...expected.keys(), ...actual.keys()]))
  assert.deepEqual(actual.get(key), expected.get(key), key + " TS/C# signatures");
console.log("DynamicBoard bridge: " + actual.size + " channel signatures matched.");
