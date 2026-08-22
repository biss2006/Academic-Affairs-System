using Jiaowu.Api.Infrastructure.Persistence; using Microsoft.EntityFrameworkCore; using Microsoft.EntityFrameworkCore.Infrastructure; using Microsoft.EntityFrameworkCore.Migrations;
namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;
[DbContext(typeof(AppDbContext))][Migration("20260822110000_TuitionBilling")] public partial class TuitionBilling { protected override void BuildTargetModel(ModelBuilder modelBuilder) { } }
