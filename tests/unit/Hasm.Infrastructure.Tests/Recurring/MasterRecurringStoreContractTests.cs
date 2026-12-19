using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>
/// A1: the parts of the SQL template store contract that need no database (the PostgreSQL facts are in MasterRecurringTemplateSqlTests, run through scripts/test-pg/local-pg-test.sh).
/// The store is built with a null resolver on purpose: a refusal that reaches SQL would throw a NullReferenceException instead of the rule violation.
/// </summary>
public class MasterRecurringStoreContractTests
{
    private static SqlRecurringTemplateStore Store() => new(null!, Guid.NewGuid());

    [Fact]
    public async Task Delete_is_refused_before_any_SQL_with_the_never_deleted_rule()
    {
        var ex = await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store().DeleteAsync(Guid.NewGuid(), default));
        Assert.Equal(RecurringTemplateRules.NeverDeleted, ex.Rule);
    }

    [Fact]
    public async Task Null_arguments_are_refused_before_any_SQL()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => Store().InsertAsync(null!, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Store().ReplaceAsync(null!, 1, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Store().WithTemplateLockAsync<int>(Guid.NewGuid(), RecurringTemplateLockMode.Edit, null!, default));
    }

    [Fact]
    public void The_in_memory_reference_and_the_sql_store_implement_the_same_port()
    {
        Assert.IsAssignableFrom<IRecurringTemplateStore>(Store());
        Assert.IsAssignableFrom<IRecurringTemplateStore>(new InMemoryRecurringTemplateStore());
    }
}
