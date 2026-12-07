namespace JobAggregator.BusinessLogic.DTOs;

/// <summary>An occupation label and how many stored jobs carry it.</summary>
public sealed record OccupationCount(string Name, int Count);
