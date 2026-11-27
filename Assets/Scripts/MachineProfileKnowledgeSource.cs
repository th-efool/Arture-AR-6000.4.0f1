using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;

/// <summary>
/// Offline knowledge source that mirrors every <see cref="MachineProfile"/> digital twin in the scene (identity,
/// type, components and their descriptions) into the on-device RAG store. Answers like "what does the impeller do"
/// then resolve locally in under a millisecond, with no network, and the machine appears in the AI's manual index.
/// Re-scanned on an interval so twins placed later in AR are picked up. Auto-created by
/// <see cref="ArtureKnowledgeSync"/>; nothing to configure.
/// </summary>
[AddComponentMenu("Arture/Machine Profile Knowledge Source")]
public sealed class MachineProfileKnowledgeSource : KnowledgeSyncSourceComponent
{
    private void Reset()
    {
        sourceId = "machines.scene";
        authority = RagRecordAuthority.Remote;
        pullIntervalSeconds = 30f;
    }

    public override string SourceId => string.IsNullOrWhiteSpace(sourceId) ? "machines.scene" : sourceId.Trim();
    public override float PullIntervalSeconds => pullIntervalSeconds > 0f ? pullIntervalSeconds : 30f;

    public override Task<KnowledgePullResult> PullAsync(KnowledgePullRequest request, CancellationToken cancellationToken)
    {
        var profiles = FindObjectsByType<MachineProfile>(FindObjectsInactive.Include);
        if (profiles == null || profiles.Length == 0)
        {
            // Twin not placed yet (AR) or scene switching: keep what we already know instead of wiping it.
            return Task.FromResult(new KnowledgePullResult { IsFullSnapshot = false });
        }

        var result = new KnowledgePullResult { IsFullSnapshot = true };
        var seenMachines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            if (profile == null) continue;
            string machineId = !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID.Trim() : profile.gameObject.name;
            if (!seenMachines.Add(machineId)) continue; // prefab duplicates share one identity
            AddMachine(profile, machineId, request?.Tenant, result.Upserts);
        }
        return Task.FromResult(result);
    }

    private static void AddMachine(MachineProfile profile, string machineId, RagTenantFilter tenant, List<DocumentChunk> output)
    {
        string name = !string.IsNullOrWhiteSpace(profile.Name) ? profile.Name.Trim() : profile.MachineType.ToString();
        string type = profile.MachineType.ToString();
        string source = $"{name} digital twin profile";
        string corp = tenant?.corporationCode ?? string.Empty;
        string factory = tenant?.factoryCode ?? string.Empty;
        string tags = $"machine, digital twin, components, {type}";

        Type enumType = null;
        try { enumType = MachineDefinitions.GetComponentEnumType(profile.MachineType); }
        catch (Exception) { /* unknown type: fall back to inspector descriptions only */ }

        var parts = new List<(string id, string description)>();
        if (profile.Components != null)
        {
            foreach (var c in profile.Components)
            {
                if (c == null) continue;
                string partId = ComponentName(enumType, c.ComponentValue);
                string description = !string.IsNullOrWhiteSpace(c.ComponentDescription)
                    ? c.ComponentDescription.Trim()
                    : ComponentDescription(enumType, c.ComponentValue);
                parts.Add((partId, description));
            }
        }

        var overview = new StringBuilder();
        overview.Append($"{name} (asset code {machineId}) is a {Humanize(type)} digital twin");
        overview.Append(parts.Count > 0 ? $" with {parts.Count} identifiable components: " : ".");
        for (int i = 0; i < parts.Count; i++)
        {
            overview.Append(Humanize(parts[i].id)).Append(" (").Append(parts[i].id).Append(')');
            overview.Append(i < parts.Count - 1 ? ", " : ".");
        }

        output.Add(new DocumentChunk($"{machineId}#overview", machineId, source, 0, overview.ToString(), null, null,
            corp, factory, tags, $"Identity and component inventory of {name} ({machineId}).", name));

        for (int i = 0; i < parts.Count; i++)
        {
            var (partId, description) = parts[i];
            if (string.IsNullOrWhiteSpace(partId)) continue;
            string text = $"{Humanize(partId)} ({partId}) of the {name} ({machineId}): " +
                          (string.IsNullOrWhiteSpace(description) ? "no description recorded." : description);
            output.Add(new DocumentChunk($"{machineId}#{partId}", machineId, source, i + 1, text, null, null,
                corp, factory, tags + ", " + partId, $"Identity and component inventory of {name} ({machineId}).", name));
        }
    }

    private static string ComponentName(Type enumType, int value)
    {
        if (enumType != null && Enum.IsDefined(enumType, value)) return Enum.GetName(enumType, value);
        return "Component" + value;
    }

    private static string ComponentDescription(Type enumType, int value)
    {
        if (enumType == null || !Enum.IsDefined(enumType, value)) return string.Empty;
        return MachineDefinitions.GetComponentDescription((Enum)Enum.ToObject(enumType, value));
    }

    /// <summary>"ElectricMotor" -> "Electric motor" so BM25 matches spoken questions.</summary>
    private static string Humanize(string identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return identifier;
        var sb = new StringBuilder(identifier.Length + 8);
        for (int i = 0; i < identifier.Length; i++)
        {
            char c = identifier[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(identifier[i - 1]) || (i + 1 < identifier.Length && char.IsLower(identifier[i + 1]))))
            {
                sb.Append(' ');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }
}

