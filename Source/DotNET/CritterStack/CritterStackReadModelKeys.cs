// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Syntax;

namespace Cratis.CritterStack.Screenplay;

static class CritterStackReadModelKeys
{
    public static ArtifactMemberRoleFact[] Select(GeneratedScreenplayDefinition baseline, IReadOnlyList<MartenReadModelIdentity> identities)
    {
        var syntax = new ReadModelsAndQueries();
        syntax.VisitApplication(baseline.Application);
        var models = syntax.Models.ToLookup(model => model.Name, StringComparer.Ordinal);
        var queries = syntax.Queries.ToLookup(query => query.ReturnType.Name.Split('.')[^1], StringComparer.Ordinal);
        var definitions = baseline.Graph.Artifacts.Where(artifact => artifact.Key.Kind == ArtifactKind.ReadModel && artifact.Variants.Count == 1)
            .ToDictionary(artifact => artifact.Key, artifact => artifact.Variants.Single().Definition);

        return [.. identities.GroupBy(identity => identity.Artifact).Select(KeyFor).OfType<ArtifactMemberRoleFact>()];

        ArtifactMemberRoleFact? KeyFor(IGrouping<ArtifactKey, MartenReadModelIdentity> group)
        {
            var (artifact, member, evidence) = group.First();
            if (member is null || group.Any(identity => identity.Member != member)) return null;
            if (!definitions.TryGetValue(artifact, out var model) || !CanStateKey(model, member, models[model.Name], queries[model.Name])) return null;
            return new()
            {
                Id = new() { Value = BackendOccurrenceKeys.FactId($"{evidence.Adapter.Id}:read-model-key:{artifact.Subject.Value}", artifact.Scope) },
                Subject = artifact.Subject,
                Evidence = evidence,
                Definition = new() { Member = new() { Artifact = artifact, Name = member }, Role = ArtifactMemberRoleKind.Identifier }
            };
        }
    }

    public static AdapterContribution AddTo(AdapterContribution contribution, ArtifactMemberRoleFact[] keys)
    {
        var additions = keys.Where(key => key.Evidence.Adapter == contribution.Adapter).ToArray();
        return additions.Length == 0 ? contribution : contribution with { Facts = [.. contribution.Facts, .. additions] };
    }

    public static AdapterRunSnapshot AddTo(AdapterRunSnapshot snapshot, ArtifactMemberRoleFact[] keys)
    {
        return keys.Length == 0 ? snapshot : snapshot with { Adapters = [.. snapshot.Adapters.Select(AddToRecord)] };

        AdapterRunRecord AddToRecord(AdapterRunRecord record)
        {
            if (record.Execution is not AdapterExecutionCompleted execution) return record;
            var additions = keys.Where(key => key.Evidence.Adapter == record.Descriptor.Identity).ToArray();
            if (additions.Length == 0) return record;
            var descriptor = record.Descriptor;
            if (!descriptor.EmittedFactCapabilities.Contains(GenerationFactCapability.ArtifactMemberRole))
            {
                descriptor = descriptor with { EmittedFactCapabilities = [.. descriptor.EmittedFactCapabilities.Append(GenerationFactCapability.ArtifactMemberRole).Order()] };
            }
            var facts = execution.Contribution.Facts.Concat(additions).OrderBy(fact => fact.Id.Value, StringComparer.Ordinal);
            return record with
            {
                Descriptor = descriptor,
                Execution = execution with
                {
                    Contribution = execution.Contribution with { Descriptor = descriptor, Facts = [.. facts] }
                }
            };
        }
    }

    static bool CanStateKey(ArtifactDefinition definition, string member, IEnumerable<ReadModelSyntax> models, IEnumerable<QuerySyntax> queries)
    {
        var properties = definition.Properties.Where(property => property.Name == member).ToArray();
        if (properties.Length != 1 || definition.Properties.Any(property => property.IsIdentifier)) return false;
        if (properties[0].Type.IsOptional || properties[0].Type.IsCollection) return false;

        var types = models.SelectMany(model => model.Properties).Where(property => property.Name == member)
            .Select(property => property.Type.Name).Distinct(StringComparer.Ordinal).ToArray();

        // Check the actual lowered queries, conservatively covering all owners of this printed name.
        return types.Length == 1 && queries.All(query => Compatible(query, member, types[0]));
    }

    static bool Compatible(QuerySyntax query, string member, string type)
    {
        if (query.ByParts.Any()) return false;
        if (query.By is not { } by) return query.ReturnType.IsCollection;
        return by.Name == member && by.Type.Name == type && !by.Type.IsOptional && !by.Type.IsCollection;
    }

    sealed class ReadModelsAndQueries : ScreenplaySyntaxWalker
    {
        public List<ReadModelSyntax> Models { get; } = [];
        public List<QuerySyntax> Queries { get; } = [];

        public override void VisitReadModel(ReadModelSyntax syntax) => Models.Add(syntax);
        public override void VisitQuery(QuerySyntax syntax) => Queries.Add(syntax);
    }
}
