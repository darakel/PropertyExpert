using Npgsql;
using PropertyExpert.Api.AssessmentRequests.Persistence;

namespace PropertyExpert.Tests.Database;

public sealed class TenantAccessTests
{
    [Test]
    public async Task TenantKeysAndOverridesAreIsolated()
    {
        await using var database = await PostgreSqlRuntime.CreateDatabase();
        await using var source = NpgsqlDataSource.Create(database.ConnectionString);
        var access = new TenantAccess(source);
        var ct = TestContext.CurrentContext.CancellationToken;

        var a = (await access.Resolve("demo-key-a", ct))!;
        var b = (await access.Resolve("demo-key-b", ct))!;
        var rulesA = await access.Rules(a, ct);
        var rulesB = await access.Rules(b, ct);
        var missing = await access.Resolve(null, ct);
        var wrong = await access.Resolve("unknown", ct);

        Assert.Multiple(() =>
        {
            Assert.That(missing, Is.Null);
            Assert.That(wrong, Is.Null);
            Assert.That(a.Id, Is.Not.EqualTo(b.Id));
            Assert.That(rulesA["DE"].Threshold, Is.EqualTo(10000));
            Assert.That(rulesB["DE"].Threshold, Is.EqualTo(5000));
            Assert.That(rulesA["DE"].AlwaysExpert, Is.EqualTo(new[] { "Fire" }));
            Assert.That(rulesB["DE"].AlwaysExpert, Is.EqualTo(new[] { "Fire", "Storm" }));
        });
    }
}