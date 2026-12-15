using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Builds default characters from shared world or visit appearance assignments.
    /// Placement, actions and interactions belong to the caller.
    /// </summary>
    public static class DefaultNpcFactory
    {
        public static VillageResidentPresentation CreateForCharacter(Transform parent, string characterId)
            => CreateForCharacter(parent, characterId, out _);

        internal static VillageResidentPresentation CreateForCharacter(
            Transform parent, string characterId, out DefaultNpcPopulation.Assignment assignment)
        {
            // Assign the whole population before spawning any scene's subset.
            // Scene order therefore cannot change a person's face or garments.
            assignment = DefaultNpcPopulation.GetAssignment(characterId);
            return CreateForAssignment(parent, assignment);
        }

        internal static VillageResidentPresentation CreateForCharacter(Transform parent, string characterId,
            bool initializeLocomotion) =>
            CreateForAssignment(parent, DefaultNpcPopulation.GetAssignment(characterId), initializeLocomotion);

        // A room spawning a group can validate the catalog once at entry.
        internal static VillageResidentPresentation CreateForCharacter(Transform parent, string characterId,
            IReadOnlyList<DefaultNpcPopulation.Assignment> population)
        {
            for (int i = 0; i < population.Count; i++)
                if (population[i].CharacterId == characterId)
                    return CreateForAssignment(parent, population[i]);
            throw new ArgumentException("No assignment for " + characterId, nameof(characterId));
        }

        /// <summary>Builds one selection already allocated by the shared population owner.</summary>
        public static VillageResidentPresentation CreateForAssignment(
            Transform parent, DefaultNpcPopulation.Assignment assignment) =>
            CreateForAssignment(parent, assignment, true);

        private static VillageResidentPresentation CreateForAssignment(
            Transform parent, DefaultNpcPopulation.Assignment assignment, bool initializeLocomotion)
        {
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));
            VillageResidentPresentation actor = Create(parent, assignment.ModelId, initializeLocomotion, assignment.CharacterId);
            try
            {
                DefaultNpcPopulation.Apply(actor, assignment);
                return actor;
            }
            catch
            {
                NpcFootstepSources.Unregister(actor.transform);
                actor.gameObject.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(actor.gameObject);
                else UnityEngine.Object.DestroyImmediate(actor.gameObject);
                throw;
            }
        }

        /// <summary>Raw model creation for authoring/preview and legacy compatibility.</summary>
        public static VillageResidentPresentation Create(Transform parent,
            string modelId = DefaultNpcCatalog.OrdinaryWorker) => Create(parent, modelId, true);

        private static VillageResidentPresentation Create(Transform parent, string modelId, bool initializeLocomotion,
            string characterId = "")
        {
            GameObject prefab = DefaultNpcCatalog.GetWardrobePrefab(DefaultNpcCatalog.WardrobeKey(modelId, characterId));
            if (prefab.GetComponent<VillageResidentPresentation>() == null)
                throw new InvalidOperationException("Default NPC model " + modelId + " has no compatible presentation.");

            GameObject instance = UnityEngine.Object.Instantiate(prefab, parent, false);
            try
            {
                var presentation = instance.GetComponent<VillageResidentPresentation>();
                if (initializeLocomotion && !DefaultNpcCatalog.IsStreetChild(modelId))
                {
                    presentation.Initialize();
                    NpcFootstepSources.Register(instance.transform);
                }
                return presentation;
            }
            catch
            {
                instance.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
                else UnityEngine.Object.DestroyImmediate(instance);
                throw;
            }
        }
    }
}
