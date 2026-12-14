using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Infrastructure.Alerts;

/// <summary>
/// Registration of the alert dispatch worker. NOT CALLED ANYWHERE (LW-M12 M-D P4): the host decides, later, to call it after it registered <see cref="AlertChannel"/> and <see cref="SmtpAlertSender"/>, and to start/stop the worker.
/// Registering does nothing by itself: no subscription, no thread and no mail until <see cref="AlertDispatchWorker.StartAsync"/> is called, and the sender is disabled unless its options enable it.
/// </summary>
public static class AlertDispatchRegistration
{
    public static IServiceCollection AddHasmAlertDispatch(this IServiceCollection services, Action<AlertDispatchOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new AlertDispatchOptions();
        if (configure is not null)
        {
            var o = new AlertDispatchOptions(); configure(o);
            options = o;
        }
        services.AddSingleton(options);
        services.AddSingleton<AlertDispatchWorker>();
        return services;
    }
}
