// Manager vs owner (project author, 2026-12-28): "a single person may support
// multiple person kit" — one manager/account holder may manage/support
// kits for MULTIPLE people, and one person may have multiple kits.
// Manager != owner and is never assumed to be: project author managing
// Eleanor's kit does not make it the project author's kit. Permissions are
// per kit (or per person, inherited by their kits).
namespace Genealogy.Dna.KitManagement;

/// <summary>What a manager may do with a supported kit.</summary>
public enum KitPermission
{
    /// <summary>Full control: markers/citation work may be proposed.</summary>
    Controlled,

    /// <summary>Notes/proposals only; no markers/citation writes proposed.</summary>
    NotesOnly,

    /// <summary>Read-only support; no proposals.</summary>
    ViewOnly,
}

/// <summary>A manager/account holder who supports kits for one or more
/// people. Distinct from kit owner/person even when the same human is
/// both (roles are recorded separately).</summary>
public sealed class KitSupportManager
{
    internal KitSupportManager(Guid managerId, string displayName, Guid? managerPersonId) =>
        (ManagerId, DisplayName, ManagerPersonId) = (managerId, displayName, managerPersonId);

    public Guid ManagerId { get; }
    public string DisplayName { get; }
    /// <summary>The manager's own person record, if any. Supporting a kit
    /// never makes the manager its owner.</summary>
    public Guid? ManagerPersonId { get; }
    public List<ManagerAssignment> Assignments { get; } = [];
    public List<AuditEntry> History { get; } = [];
}

/// <summary>Manager supports a person (all their kits) or one specific kit,
/// at a stated permission. Kit-level assignment overrides person-level.</summary>
public sealed record ManagerAssignment(
    Guid ManagerId,
    Guid PersonId,
    Guid? KitId,
    KitPermission Permission,
    string GrantedBy,
    string Note,
    DateTimeOffset GrantedUtc);
