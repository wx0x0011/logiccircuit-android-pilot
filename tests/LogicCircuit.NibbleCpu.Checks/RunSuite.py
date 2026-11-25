"""Invoke NibbleCPU's original tests() without running its desktop report writer."""
import ast
import json

module = ast.parse(suite_source, suite_file)
declarations = []
for statement in module.body:
    if isinstance(statement, (ast.Import, ast.ImportFrom, ast.FunctionDef)):
        declarations.append(statement)
    elif isinstance(statement, ast.Assign) and all(isinstance(target, ast.Name) for target in statement.targets):
        # The original suite initializes its assertion counter and report with literals.
        # Leave out computed assignments, file operations, and the desktop runner's footer.
        try:
            ast.literal_eval(statement.value)
        except (TypeError, ValueError):
            continue
        declarations.append(statement)
module.body = declarations
exec(compile(module, suite_file, "exec"))
tests()
report["assertions"] = checks
report_json = json.dumps(report)
