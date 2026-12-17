using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.1 S6b / S7b, the parts that need no database: the pinned allow-list, the payloads, the authorization shape, the keyed creation row, the audit-event and notice codes, the routing and the fail-closed seams.</summary>
public class EmergencyAccountUnitTests
{
    private static IdentityKeys Keys() => new(new InMemoryKekRing("k1", Enumerable.Repeat((byte)7, 32).ToArray()));

    [Fact]
    public void The_allow_list_is_pinned_and_a_new_permission_fails_this_test()
    {
        Assert.Equal(["audit.anchor", "audit.verify", "backup.run", "backup.verify", "system.status.read", "users.state.read"], EmergencyAccessPolicy.AllowedPermissions.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["approval.approve", "approval.request", "identity.administrator", "mfa.enrol.other", "mfa.recover.other", "restore.execute", "role.grant", "user.state.self"], EmergencyAccessPolicy.NeverAllowed.Order(StringComparer.Ordinal).ToArray());
        Assert.Empty(EmergencyAccessPolicy.AllowedPermissions.Intersect(EmergencyAccessPolicy.NeverAllowed));
        Assert.All(EmergencyAccessPolicy.NeverAllowed, p => Assert.False(EmergencyAccessPolicy.IsAllowed(p)));
        Assert.False(EmergencyAccessPolicy.IsAllowed("anything.else"));
    }

    [Fact]
    public void The_allow_list_is_not_a_mutable_collection_and_the_emergency_account_is_never_an_approver()
    {
        Assert.Throws<NotSupportedException>(() => ((ISet<string>)EmergencyAccessPolicy.AllowedPermissions).Add("approval.approve"));
        Assert.False(EmergencyAccessPolicy.IsAllowed("approval.approve"));
        Assert.DoesNotContain(EmergencyAccessPolicy.AllowedPermissions, p => p.StartsWith("approval", StringComparison.Ordinal) || p.StartsWith("role", StringComparison.Ordinal));
    }

    [Fact]
    public void Approval_payloads_are_canonical_single_purpose_and_distinct()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Assert.Equal("{\"kind\":\"emergency-create\",\"login\":\"em.break\"}", EmergencyApprovals.CreatePayload("em.break").Json);
        Assert.Equal("{\"kind\":\"emergency-rotate\",\"user\":\"11111111-2222-3333-4444-555555555555\"}", EmergencyApprovals.RotatePayload(id).Json);
        Assert.NotEqual(EmergencyApprovals.CreatePayload("a.b.c").Hash, EmergencyApprovals.CreatePayload("a.b.d").Hash);
        Assert.NotEqual(EmergencyApprovals.CreatePayload("a.b.c").Hash, EmergencyApprovals.RotatePayload(id).Hash);
    }

    [Fact]
    public void Exactly_one_authorization_is_valid()
    {
        var claim = new ApprovalClaim(null!, Guid.NewGuid(), "admin-tool:x@y");
        Assert.True(EmergencyAuthorization.Approval(claim).IsValid);
        Assert.True(EmergencyAuthorization.Token("HDR1.x").IsValid);
        Assert.False(new EmergencyAuthorization(claim, "HDR1.x").IsValid);          // both
        Assert.False(new EmergencyAuthorization(null, null).IsValid);               // none
        Assert.False(EmergencyAuthorization.Token("   ").IsValid);
        Assert.False(EmergencyAuthorization.Token(new string('a', 65537)).IsValid);
    }

    [Fact]
    public void The_keyed_creation_row_verifies_is_never_an_administrator_and_a_cleared_flag_does_not_verify()
    {
        var keys = Keys();
        var row = UserRow.ForNewEmergencyUser(keys, Guid.NewGuid(), "em.break", "hash");
        Assert.True(row.IsEmergency); Assert.False(row.IsAdministrator);
        Assert.Equal((short)UserState.Disabled, row.State); Assert.Equal((short)MfaState.Enrolled, row.MfaState);
        Assert.True(row.IsValid(keys)); Assert.True(row.TrustedEmergency(keys));
        Assert.Null((row with { IsEmergency = false }).TrustedEmergency(keys));      // flag cleared without the key: not an authentic row
        Assert.Null((row with { IsAdministrator = true }).TrustedEmergency(keys));   // promotion without the key: not authentic
        Assert.Null((row with { State = 0 }).TrustedEmergency(keys));                // state flip without the key: not authentic
    }

    [Fact]
    public void Audit_event_and_notice_codes_are_allocated_and_do_not_collide()
    {
        short[] codes = [EmergencyAuditEvents.Created, EmergencyAuditEvents.Activated, EmergencyAuditEvents.Deactivated, EmergencyAuditEvents.Rotated, EmergencyAuditEvents.Refused, DrAuditEvents.ResetExecuted, DrAuditEvents.ResetRefused];
        Assert.Equal([1354, 1355, 1356, 1357, 1358, 1359, 1360], codes.Select(c => (int)c).ToArray());
        short[] existing = [.. typeof(ApprovalAuditEvents).GetFields().Where(f => f.IsLiteral).Select(f => (short)f.GetRawConstantValue()!), .. typeof(MfaAuditEvents).GetFields().Where(f => f.IsLiteral).Select(f => (short)f.GetRawConstantValue()!)];
        Assert.Empty(codes.Intersect(existing));
        foreach (var c in new[] { SecurityNoticeCatalog.EmergencyCreated, SecurityNoticeCatalog.EmergencyDeactivated, SecurityNoticeCatalog.EmergencyRotated, SecurityNoticeCatalog.EmergencyActivated, SecurityNoticeCatalog.DisasterRecoveryUsed })
        {
            Assert.True(SecurityNoticeCatalog.IsKnown(c));
            var (ar, en) = SecurityNoticeCatalog.TextFor(c);
            Assert.False(string.IsNullOrWhiteSpace(ar)); Assert.False(string.IsNullOrWhiteSpace(en));
        }
        Assert.Equal(new short[] { 8, 9, 10 }, new[] { SecurityNoticeCatalog.EmergencyCreated, SecurityNoticeCatalog.EmergencyDeactivated, SecurityNoticeCatalog.EmergencyRotated });
    }

    [Fact]
    public void Only_create_and_rotate_are_wired_approval_consumers_and_activate_has_no_approval_operation()
    {
        Assert.True(ApprovalOperationPolicy.For(ApprovalOperation.EmergencyCreate).Wired);
        Assert.True(ApprovalOperationPolicy.For(ApprovalOperation.EmergencyRotate).Wired);
        Assert.False(ApprovalOperationPolicy.For(ApprovalOperation.DrKeysChange).Wired);
        Assert.DoesNotContain(Enum.GetNames<ApprovalOperation>(), n => n.Contains("Activate", StringComparison.Ordinal));   // activation is Q only (section 5)
    }

    [Fact]
    public void The_emergency_commands_are_classified_and_none_is_a_routed_role_grant()
    {
        foreach (var c in new[] { "emergency-approval-request", "emergency-create", "emergency-activate", "emergency-deactivate", "emergency-rotate", "mfa-dr-reset" })
        {
            Assert.True(ApprovalRouting.AdminCommands.TryGetValue(c, out var rule), c);
            Assert.Equal(RouteClass.NotPrivilegeGranting, rule!.Class);
            Assert.DoesNotContain(c, ApprovalRouting.RoutedCommands);
        }
    }

    [Fact]
    public void The_two_services_have_no_public_constructor_that_selects_a_verifier_and_the_second_layer_exists_internally()
    {
        foreach (var type in new[] { typeof(EmergencyAccountService), typeof(DrResetService) })
        {
            Assert.DoesNotContain(type.GetConstructors().Where(c => c.IsPublic).SelectMany(c => c.GetParameters()), p => p.ParameterType == typeof(IDrTokenVerifier));
            Assert.Contains(type.GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance), c => c.GetParameters().Any(p => p.ParameterType == typeof(IDrTokenVerifier)));
        }
    }

    [Fact]
    public void Detail_fields_are_read_back_exactly_and_a_forged_label_is_not_matched()
    {
        Assert.True(EmergencyAccountService.TryField("operation: emergency.create; authorization: approval; signers: ; epoch: 7; executor: admin-tool:a@b", "epoch", out var e));
        Assert.Equal("7", e);
        Assert.False(EmergencyAccountService.TryField("operation: x; xepoch: 7; executor: y", "epoch", out _));       // a longer label never matches
        Assert.False(EmergencyAccountService.TryField("operation: x; executor: y", "epoch", out _));
        Assert.True(EmergencyAccountService.TryField("until: 2026-12-14T10:00:00Z; reason: r", "until", out var u)); Assert.Equal("2026-12-14T10:00:00Z", u);
    }

    [Fact]
    public async Task The_unavailable_verifier_refuses_every_dr_operation_the_new_consumers_use()
    {
        var v = new UnavailableDrTokenVerifier();
        foreach (var op in new[] { "mfa.dr.reset", "emergency.activate", "emergency.create", "emergency.rotate" })
            Assert.Equal("dr_verifier_unavailable", (await v.VerifyAsync("HDR1.any", new DrTokenExpectation(op, Guid.NewGuid(), null), default)).Code);
    }

    [Fact]
    public void A_nonce_of_the_format_maximum_is_kept_whole_in_audit_details_without_opening_injection()
    {
        var nonce = Convert.ToBase64String(new byte[64]).TrimEnd('=').Replace('+', '-').Replace('/', '_');   // 64 bytes: 86 characters
        Assert.Equal(86, nonce.Length);
        Assert.Equal(nonce, EmergencyText.SafeNonce(nonce));
        Assert.Equal(64, EmergencyText.Safe(nonce)!.Length);                                                  // other fields stay bounded
        var hostile = EmergencyText.SafeNonce("abc; executor: evil\nx" + new string('a', 200))!;
        Assert.DoesNotContain(';', hostile); Assert.DoesNotContain(' ', hostile); Assert.DoesNotContain('\n', hostile);
        Assert.Equal(96, hostile.Length);
    }

    [Fact]
    public void Every_login_lookup_that_precedes_a_grant_in_AccessService_excludes_the_emergency_account()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        var text = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Access", "AccessService.cs"));
        var lookups = System.Text.RegularExpressions.Regex.Matches(text, @"SELECT \{U\.Id\}[^\n]*WHERE \{U\.Login\} = @l AND \{U\.State\} = 0[^\n]*").Select(m => m.Value).ToList();
        Assert.True(lookups.Count >= 3);
        Assert.All(lookups, l => Assert.Contains("NOT {EF.IsEmergency}", l));
    }
}
