using Hasm.Infrastructure.Updates;

namespace Hasm.Admin.Commands;

/// <summary>
/// LB-1 (f): the <c>update-resume</c> administrative command (forward resume after the point of no return, D-176). NEVER dispatched by this change: <c>Program.cs</c> and <c>ApprovalRouting.AdminCommands</c> are Cloud's
/// (REQUEST-006). All logic and tests live in <see cref="UpdateForwardResume"/>; this class only gives Cloud one stable entry point.
/// </summary>
public static class UpdateResumeCommand
{
    public const string Name = UpdateForwardResume.CommandName;
    public static bool IsValid(string[] args) => UpdateForwardResume.IsValid(args);
    public static int Run(string[] args, TextWriter output, TextWriter error, UpdateApplyPorts? ports) => UpdateForwardResume.Run(args, output, error, ports);
}
