namespace DualDesk.Host.Core;

public interface IHyperVCommandRunner
{
    Task<string> ExecuteAsync(string script, CancellationToken cancellationToken);
}
