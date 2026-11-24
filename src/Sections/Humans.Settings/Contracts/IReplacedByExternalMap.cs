using Humans.Base.Interfaces;

namespace Humans.Settings.Contracts;

/// <summary>
/// Marks the section whose own map the admin-set external map stands in for. While a map address is set, that
/// section counts as switched off (<see cref="ISectionSwitches"/>), whatever the event's own list says: an
/// organisation gets one map, not two.
/// </summary>
public interface IReplacedByExternalMap : ISectionContribution;
