using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Cheques.Register;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

/// <summary>
/// CLOUD-NIGHT-FIN (FIN-11, T-CASH-005): composition of the cheque register WRITE seam in its CLOSED state. The gate is <see cref="ClosedChequeWriteGate"/> (TryAdd: an isolated test host that registers its own gate first wins; production never does,
/// D-214). Nothing here opens the gate: both routes answer 501 <c>cheque_writes_not_enabled</c> to a caller who holds the permission at the branch, and refuse everybody else (403 / 404) before the gate is even consulted.
/// </summary>
public static class ChequeWriteSetup
{
    public static IServiceCollection AddHasmChequeWrites(this IServiceCollection services)
    {
        services.TryAddSingleton<IChequeWriteGate>(ClosedChequeWriteGate.Instance);
        services.TryAddSingleton(sp => new ChequeRegisterService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton(sp => new AuthorizedChequeService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<ChequeRegisterService>(), sp.GetRequiredService<IChequeWriteGate>()));
        return services;
    }
}

/// <summary>
/// POST /api/v1/company/cheques and POST /api/v1/company/cheques/{id}/transitions over <see cref="AuthorizedChequeService"/> (<c>company.cheques.register</c> ordinary, <c>company.cheques.transition</c> privileged, BRANCH scope; no new code).
/// Order: 401, 409 company_not_selected, then the service guard (403 forbidden when the code is held nowhere; 404 <c>branch_not_found</c> / <c>cheque_not_found</c> when the branch is not covered, so existence never leaks; 501 <c>cheque_writes_not_enabled</c> while the gate is closed),
/// and only then the register rules (400 / 409 / 412 / 428). NOTE (review L-1): the only 400s answered BEFORE the service guard are purely syntactic (null body, malformed id, malformed or missing If-Match); they read no company data and name no resource, so they leak nothing (same pattern as AllocationEndpoints); every 400 that depends on the cheque or the branch comes after the guard. The company comes only from the session. An unparseable body field is passed on as missing and judged by the service AFTER the guard. A refused write changes nothing; nothing is posted.
/// </summary>
public static class ChequeWriteEndpoints
{
    public sealed record RegisterBody(string? Direction, Guid? BranchId, string? BankName, string? ChequeNumber, Guid? PartyId, string? CurrencyCode, string? Amount, string? IssueDate, string? DueDate, string? IdempotencyKey);
    public sealed record TransitionBody(string? ToState, string? Note, string? IdempotencyKey);

    public static void MapChequeWriteEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/cheques").RequireAuthorization();
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapPost("", Register).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id}/transitions", Transition).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static IResult Answer<T>(ConfigResult<T> r, Func<T, object> body, Func<T, long?>? revision = null) =>
        !r.IsOk && r.Status == ConfigStatus.PreconditionFailed && r.Code == AuthorizedChequeService.GateClosedCode
            ? Results.Json(new { error = AuthorizedChequeService.GateClosedCode }, statusCode: 501)
            : CompanyConfigurationEndpoints.Map(r, body, revision);

    private static decimal? Amount(string? text) =>
        text is { Length: > 0 and <= 40 } && decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var a) ? a : null;

    private static DateOnly? Day(string? text) =>
        text is not null && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static async Task<IResult> Register(HttpContext http, AccessService access, AuthorizedChequeService svc, RegisterBody? body)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (body is null) return Lw14Http.Bad("body", "required");
        ChequeDirection? direction = body.Direction switch { "incoming" => ChequeDirection.Incoming, "outgoing" => ChequeDirection.Outgoing, _ => null };
        var input = new ChequeInput(direction, body.BranchId, body.BankName, body.ChequeNumber, body.PartyId, body.CurrencyCode, Amount(body.Amount), Day(body.IssueDate), Day(body.DueDate), body.IdempotencyKey);
        var r = await svc.RegisterAsync(actor!.UserId, actor.CompanyId, input, http.RequestAborted);
        if (r.IsOk) return Results.Json(ChequeReadEndpoints.Body(r.Value!), statusCode: r.Value!.Replayed ? 200 : 201);
        return Answer(r, v => ChequeReadEndpoints.Body(v));
    }

    private static async Task<IResult> Transition(string id, HttpContext http, AccessService access, AuthorizedChequeService svc, TransitionBody? body)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(id, out var chequeId) || chequeId == Guid.Empty) return Lw14Http.Bad("id");
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        if (body is null) return Lw14Http.Bad("body", "required");
        ChequeState? to = null;
        foreach (var s in Enum.GetValues<ChequeState>()) if (ChequeReadEndpoints.StateName(s) == body.ToState) to = s;
        var r = await svc.TransitionAsync(actor!.UserId, actor.CompanyId, chequeId, expected, new ChequeTransitionInput(to, body.Note, body.IdempotencyKey), http.RequestAborted);
        return Answer(r, v => new { cheque = ChequeReadEndpoints.Body(v.Cheque), transition = ChequeReadEndpoints.TransitionBody(v.Transition), replayed = v.Replayed }, v => v.Cheque.Revision);
    }
}
