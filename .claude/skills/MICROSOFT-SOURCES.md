# Microsoft WinUI skills

Vendored from https://github.com/microsoft/winappCli at commit
`ef050f71f2db8efc2516655a30c0f72e9a353e47`, directory
`plugins/winui/agent-plugin/skills/`.

Included complete directories: winui-setup, winui-dev-workflow, winui-design,
winui-code-review, winui-ui-testing, winui-packaging. License: MICROSOFT-LICENSE.
Upstream files are unmodified; project-specific policy belongs in CLAUDE.md.

The desktop app deliberately uses portable unpackaged deployment and JIT, not
the upstream default MSIX/AOT distribution. The user's testing approval gate
takes precedence over instructions to build, run, review, or test immediately.
