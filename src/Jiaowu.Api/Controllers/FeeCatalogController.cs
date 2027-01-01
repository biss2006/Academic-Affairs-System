using Jiaowu.Api.Modules.CampusServices.Application.Commands;
using Jiaowu.Api.Modules.CampusServices.Application.Queries;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController, Authorize, Route("api/fee-catalog")]
public sealed class FeeCatalogController(AppDbContext db) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    [HttpGet]
    [Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> List(CancellationToken ct) =>
        this.Respond(await new FeeCatalogQueries(db, User).List(ct));

    [HttpGet("payments"), Authorize(Roles = Managers + "," + SystemRoles.Student)]
    public async Task<ActionResult> Payments(CancellationToken ct) =>
        this.Respond(await new FeeCatalogQueries(db, User).Payments(ct));

    [HttpPost, Authorize(Roles = Managers)]
    public async Task<ActionResult> Create(FeeItemRequest request, CancellationToken ct) =>
        this.Respond(await new FeeCatalogCommands(db, User).Create(request, ct));

    [HttpPut("{id:guid}"), Authorize(Roles = Managers)]
    public async Task<ActionResult> Update(Guid id, FeeItemRequest request, CancellationToken ct) =>
        this.Respond(await new FeeCatalogCommands(db, User).Update(id, request, ct));

    [HttpPost("{id:guid}/pay"), Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Pay(Guid id, FeePayRequest request, CancellationToken ct) =>
        this.Respond(await new FeeCatalogCommands(db, User).Pay(id, request, ct));
}
