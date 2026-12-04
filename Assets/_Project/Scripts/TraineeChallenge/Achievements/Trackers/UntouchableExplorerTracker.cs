using UnityEngine;
using UnityEngine.SceneManagement;

namespace LeavingPlerotus.TraineeChallenge.Achievements
{
    /// <summary>
    /// Untouchable Explorer: limpar uma sala de combate inteira sem sofrer dano.
    ///
    /// Como detecta (sem alterar o jogo):
    ///   Usa os eventos estáticos PlayerHealth.OnPlayerDamaged e RoomController.OnRoomCleared —
    ///   exatamente a mesma regra de "Clean Room" que o SuitHealingSystem já aplica ao traje.
    ///   O registro de dano é zerado a cada sala concluída e a cada troca de cena.
    ///   Limitação conhecida: o RoomController não avisa quando o combate começa, então dano sofrido
    ///   no corredor antes de entrar na sala também invalida a tentativa (regra mais rígida, nunca mais branda).
    /// </summary>
    public class UntouchableExplorerTracker : AchievementTrackerBase
    {
        private bool tookDamageSinceLastClear;

        protected override string AchievementId => AchievementIds.UntouchableExplorer;

        protected override void SubscribeStaticSources()
        {
            PlayerHealth.OnPlayerDamaged += HandlePlayerDamaged;
            RoomController.OnRoomCleared += HandleRoomCleared;
        }

        protected override void UnsubscribeStaticSources()
        {
            PlayerHealth.OnPlayerDamaged -= HandlePlayerDamaged;
            RoomController.OnRoomCleared -= HandleRoomCleared;
        }

        protected override void OnSceneChanged(Scene scene)
        {
            tookDamageSinceLastClear = false;
        }

        private void HandlePlayerDamaged(int damage, GameObject attacker)
        {
            if (damage > 0) tookDamageSinceLastClear = true;
        }

        private void HandleRoomCleared(RoomController room)
        {
            bool wasFlawless = !tookDamageSinceLastClear;
            tookDamageSinceLastClear = false;

            if (IsAchievementDone || !wasFlawless || !IsCombatRoom(room)) return;
            ReportUnlock();
        }

        /// <summary>
        /// Ignora Safe Room, corredores higienizados e salas pacíficas, que não têm combate.
        /// </summary>
        private static bool IsCombatRoom(RoomController room)
        {
            if (room == null || room.isSafeRoom) return false;
            return room.roomCategory != RoomController.RoomCategory.SafeRoom &&
                   room.roomCategory != RoomController.RoomCategory.Contemplation;
        }
    }
}
