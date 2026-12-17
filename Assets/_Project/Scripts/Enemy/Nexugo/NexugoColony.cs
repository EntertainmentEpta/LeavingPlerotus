using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Coordenador estático da colônia de Nexugos.
/// • Mantém o registro de Nexugos inteiros e fragmentos vivos.
/// • Faz as reservas "atômicas" de cura e fusão: o fragmento é marcado como consumido
///   ANTES de qualquer efeito, para nenhuma cura ou fusão acontecer em dobro.
/// • Cuida da entrada/saída na lista activeEnemies da sala, para a sala nunca fechar
///   no meio de uma divisão ou fusão.
/// </summary>
public static class NexugoColony
{
    /// <summary>Teto de fragmentos vivos ao mesmo tempo. Acima disso, novos fragmentos só fogem e derretem.</summary>
    public const int MaxFragments = 12;

    private static readonly List<Nexugo_AI> nexugos = new List<Nexugo_AI>();
    private static readonly List<NexugoFragment_AI> fragments = new List<NexugoFragment_AI>();

    public static IReadOnlyList<Nexugo_AI> Nexugos => nexugos;
    public static IReadOnlyList<NexugoFragment_AI> Fragments => fragments;

    // Limpa os registros ao entrar em Play sem domain reload
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        nexugos.Clear();
        fragments.Clear();
    }

    public static void Register(Nexugo_AI n) { if (n != null && !nexugos.Contains(n)) nexugos.Add(n); }
    public static void Unregister(Nexugo_AI n) { nexugos.Remove(n); }
    public static void Register(NexugoFragment_AI f) { if (f != null && !fragments.Contains(f)) fragments.Add(f); }
    public static void Unregister(NexugoFragment_AI f) { fragments.Remove(f); }

    public static int AliveFragmentCount()
    {
        int count = 0;
        for (int i = 0; i < fragments.Count; i++)
            if (fragments[i] != null && !fragments[i].IsConsumed) count++;
        return count;
    }

    // ─────────────────────────── Sala ───────────────────────────

    /// <summary>Coloca o inimigo na lista da sala (se houver) e liga o DummyHealth a ela.</summary>
    public static void AddToRoom(GameObject enemy, RoomController room)
    {
        if (enemy == null || room == null) return;
        DummyHealth dh = enemy.GetComponent<DummyHealth>();
        if (dh != null) dh.owningRoom = room;
        if (!room.activeEnemies.Contains(enemy)) room.activeEnemies.Add(enemy);
    }

    /// <summary>Tira o inimigo da lista da sala sem disparar a checagem de onda (a sala limpa sozinha no Update).</summary>
    public static void RemoveFromRoom(GameObject enemy, RoomController room)
    {
        if (enemy == null || room == null) return;
        room.activeEnemies.Remove(enemy);
    }

    // ─────────────────────────── Cura ───────────────────────────

    // Obs.: não usar isActiveAndEnabled — o hit-stop do DummyHealth desliga o Nexugo_AI por instantes
    // a cada golpe, e o alvo "sumia" justamente quando estava sendo atacado (ferido).
    public static bool CanBeHealed(Nexugo_AI n) =>
        n != null && n.gameObject.activeInHierarchy && n.IsAlive && n.Health != null && n.Health.CurrentHealth < n.Health.maxHealth;

    /// <summary>
    /// Consome o fragmento e cura o Nexugo alvo. Retorna false se o fragmento já foi reservado
    /// por outro pedido ou se o alvo não precisa mais de cura.
    /// </summary>
    public static bool TryHeal(NexugoFragment_AI fragment, Nexugo_AI target, float healPercent)
    {
        if (fragment == null || fragment.IsConsumed || !CanBeHealed(target)) return false;

        fragment.MarkConsumed(); // reserva antes de qualquer efeito
        int amount = Mathf.Max(1, Mathf.RoundToInt(target.Health.maxHealth * healPercent));
        target.ReceiveHeal(amount);
        fragment.AbsorbInto(target.transform);
        Debug.Log($"[NEXUGO] Fragmento curou {target.name} em {amount} ({target.Health.CurrentHealth}/{target.Health.maxHealth}).");
        return true;
    }

    // ─────────────────────────── Fusão ───────────────────────────

    private static readonly List<NexugoFragment_AI> scratch = new List<NexugoFragment_AI>(8);

    /// <summary>Preenche "result" com os fragmentos livres mais próximos de "origin" (incluindo "self").</summary>
    public static void GetNearestFree(NexugoFragment_AI self, Vector3 origin, float radius, int max, List<NexugoFragment_AI> result)
    {
        result.Clear();
        scratch.Clear();
        float r2 = radius * radius;
        for (int i = 0; i < fragments.Count; i++)
        {
            NexugoFragment_AI f = fragments[i];
            if (f == null || !f.IsAvailableForFusion) continue;
            if ((f.transform.position - origin).sqrMagnitude <= r2) scratch.Add(f);
        }
        scratch.Sort((a, b) =>
            (a.transform.position - origin).sqrMagnitude.CompareTo((b.transform.position - origin).sqrMagnitude));
        for (int i = 0; i < scratch.Count && result.Count < max; i++) result.Add(scratch[i]);
        if (self != null && self.IsAvailableForFusion && !result.Contains(self))
        {
            if (result.Count >= max) result.RemoveAt(result.Count - 1);
            result.Insert(0, self);
        }
    }

    /// <summary>
    /// Funde exatamente 4 fragmentos num Nexugo novo com 100% de vida.
    /// Ordem segura: reserva os 4 → cria o Nexugo e coloca na sala → só então remove os fragmentos.
    /// </summary>
    public static bool TryFuse(List<NexugoFragment_AI> group, GameObject nexugoPrefab)
    {
        if (group == null || group.Count < 4 || nexugoPrefab == null) return false;
        for (int i = 0; i < 4; i++)
            if (group[i] == null || !group[i].IsAvailableForFusion) return false;

        // 1) Reserva
        Vector3 center = Vector3.zero;
        RoomController room = null;
        for (int i = 0; i < 4; i++)
        {
            group[i].MarkConsumed();
            center += group[i].transform.position;
            if (room == null) room = group[i].Room;
        }
        center /= 4f;

        // 2) Nexugo novo entra na sala antes dos fragmentos saírem
        GameObject reborn = Object.Instantiate(nexugoPrefab, center, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        reborn.name = nexugoPrefab.name + "_Reconstruido";
        Nexugo_AI ai = reborn.GetComponent<Nexugo_AI>();
        if (ai != null) ai.MarkAsReconstructed();
        DummyHealth dh = reborn.GetComponent<DummyHealth>();
        if (dh != null) dh.originalPrefab = nexugoPrefab;
        AddToRoom(reborn, room);

        // 3) Fragmentos são absorvidos no ponto de encontro
        for (int i = 0; i < 4; i++)
            group[i].AbsorbInto(reborn.transform);

        Debug.Log($"[NEXUGO] 4 fragmentos se fundiram num Nexugo novo em {center}.");
        return true;
    }
}
