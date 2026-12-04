using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Progresso salvo de uma única conquista.
    /// </summary>
    [Serializable]
    public class AchievementProgressEntry
    {
        public string achievementId;
        public int progress;
        public bool isUnlocked;
        public string unlockedAtUtc;
    }

    /// <summary>
    /// Formato do arquivo JSON de conquistas.
    /// </summary>
    [Serializable]
    public class AchievementSaveData
    {
        public int version = 1;
        public List<AchievementProgressEntry> entries = new List<AchievementProgressEntry>();
    }

    /// <summary>
    /// Persistência própria das conquistas em um JSON separado (nível de CONTA, não de slot).
    /// Propositalmente NÃO usa o SaveManager/PersistentSaveData do jogo, para não alterar o formato do save oficial.
    /// </summary>
    public class AchievementProgressStore
    {
        public const string DefaultFileName = "trainee_achievements.json";

        private readonly string filePath;
        private readonly Dictionary<string, AchievementProgressEntry> entriesById =
            new Dictionary<string, AchievementProgressEntry>();

        public AchievementProgressStore(string fileName = DefaultFileName)
        {
            filePath = Path.Combine(Application.persistentDataPath, fileName);
        }

        public string FilePath => filePath;

        /// <summary>
        /// Lê o arquivo do disco. Se não existir ou estiver corrompido, começa vazio.
        /// </summary>
        public void Load()
        {
            entriesById.Clear();
            if (!File.Exists(filePath)) return;

            try
            {
                AchievementSaveData data = JsonUtility.FromJson<AchievementSaveData>(File.ReadAllText(filePath));
                if (data == null || data.entries == null) return;

                for (int i = 0; i < data.entries.Count; i++)
                {
                    AchievementProgressEntry entry = data.entries[i];
                    if (entry != null && !string.IsNullOrEmpty(entry.achievementId))
                    {
                        entriesById[entry.achievementId] = entry;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Achievements] Falha ao ler '{filePath}': {e.Message}. Progresso iniciado vazio.");
            }
        }

        /// <summary>
        /// Grava todo o progresso no disco (escrita atômica via arquivo temporário).
        /// </summary>
        public void Save()
        {
            AchievementSaveData data = new AchievementSaveData();
            data.entries.AddRange(entriesById.Values);

            try
            {
                string tempPath = filePath + ".tmp";
                File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));
                if (File.Exists(filePath)) File.Delete(filePath);
                File.Move(tempPath, filePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Achievements] Falha ao salvar '{filePath}': {e.Message}");
            }
        }

        /// <summary>
        /// Retorna (criando se necessário) o registro de progresso da conquista.
        /// </summary>
        public AchievementProgressEntry GetOrCreate(string achievementId)
        {
            if (!entriesById.TryGetValue(achievementId, out AchievementProgressEntry entry))
            {
                entry = new AchievementProgressEntry { achievementId = achievementId };
                entriesById[achievementId] = entry;
            }
            return entry;
        }

        /// <summary>
        /// Apaga todo o progresso (memória e disco). Usado apenas pela Sandbox/debug.
        /// </summary>
        public void ResetAll()
        {
            entriesById.Clear();
            try
            {
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Achievements] Falha ao apagar '{filePath}': {e.Message}");
            }
        }
    }
}
