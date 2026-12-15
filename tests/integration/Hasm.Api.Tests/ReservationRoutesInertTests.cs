using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Hasm.Api.Company;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Api.Tests;

/// <summary>Reservations are INERT (D-647): no route under the reservations prefix is mapped and no ReservationService is registered. Activation changes this test deliberately (it is a protected-by-review pin, never to be loosened to pass).</summary>
public class ReservationRoutesInertTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void No_reservation_route_is_mapped_and_no_service_is_registered()
    {
        var paths = factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => "/" + (e.RoutePattern.RawText ?? "").Trim('/')).ToList();
        Assert.DoesNotContain(paths, p => p.StartsWith(ReservationEndpoints.Prefix, StringComparison.OrdinalIgnoreCase));
        Assert.Null(factory.Services.GetService<ReservationService>());
        Assert.Null(factory.Services.GetService<IReservationStore>());
    }
}
