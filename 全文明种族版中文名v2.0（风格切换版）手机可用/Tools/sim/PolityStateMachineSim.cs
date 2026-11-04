using Chinese_Name.lineage;

namespace SuccessionSim
{
    internal static partial class Program
    {
        private static void RunPolityStateMachine()
        {
            NoneToDynastic();
            NoneToProvisional();
            DynasticToProvisionalByOppositeSex();
            DynasticToProvisionalByCityFallback();
            ProvisionalWithoutFounderDoesNotPromote();
            ProvisionalWithFounderRestoresDynasty();
            ClearLeavesNothing();
            NewDynastyReplacesFounder();
            InvalidFounderKeepsState();
            ProvisionalFoundingDoesNotOverwriteDynasty();
        }

        private static void NoneToDynastic()
        {
            PolityState state = PolityStateMachine.ApplyDynasticFounding(PolityState.None, 100L);
            ExpectPolity("法统：无朝→开国建朝", state, PolityAuthority.Dynastic, -1L, 100L);
        }

        private static void NoneToProvisional()
        {
            PolityState state = PolityStateMachine.ApplyProvisionalFounding(PolityState.None, 200L);
            ExpectPolity("法统：无朝→临时建国", state, PolityAuthority.Provisional, 200L, -1L);
        }

        private static void DynasticToProvisionalByOppositeSex()
        {
            PolityState state = PolityStateMachine.ApplyOppositeSexHeir(
                PolityState.Dynastic(100L), 300L);
            ExpectPolity("法统：异性承接保留太祖", state, PolityAuthority.Provisional, 300L, 100L);
        }

        private static void DynasticToProvisionalByCityFallback()
        {
            PolityState state = PolityStateMachine.ApplyCityFallback(
                PolityState.Dynastic(100L), 301L);
            ExpectPolity("法统：城主兜底保留太祖", state, PolityAuthority.Provisional, 301L, 100L);
        }

        private static void ProvisionalWithoutFounderDoesNotPromote()
        {
            PolityState provisional = PolityStateMachine.ApplyProvisionalFounding(
                PolityState.None, 200L);
            PolityState state = PolityStateMachine.ApplyProvisionalHeir(provisional, 401L, true);
            ExpectPolity("法统：无太祖不追认", state, PolityAuthority.Provisional, 401L, -1L);
        }

        private static void ProvisionalWithFounderRestoresDynasty()
        {
            PolityState provisional = PolityState.Provisional(300L, 100L);
            PolityState state = PolityStateMachine.ApplyProvisionalHeir(provisional, 402L, true);
            ExpectPolity("法统：旧朝血亲复统", state, PolityAuthority.Dynastic, -1L, 100L);
        }

        private static void ClearLeavesNothing()
        {
            PolityState state = PolityStateMachine.Clear();
            ExpectPolity("法统：清空无残留", state, PolityAuthority.None, -1L, -1L);
        }

        private static void NewDynastyReplacesFounder()
        {
            PolityState state = PolityStateMachine.ApplyDynasticFounding(
                PolityState.Dynastic(100L), 500L);
            ExpectPolity("法统：新朝换太祖", state, PolityAuthority.Dynastic, -1L, 500L);
        }

        private static void InvalidFounderKeepsState()
        {
            PolityState state = PolityStateMachine.ApplyDynasticFounding(
                PolityState.Dynastic(100L), -1L);
            ExpectPolity("法统：非法太祖不改状态", state, PolityAuthority.Dynastic, -1L, 100L);
        }

        private static void ProvisionalFoundingDoesNotOverwriteDynasty()
        {
            PolityState state = PolityStateMachine.ApplyProvisionalFounding(
                PolityState.Dynastic(100L), 600L);
            ExpectPolity("法统：临时建国不覆盖旧朝", state, PolityAuthority.Dynastic, -1L, 100L);
        }

        private static void ExpectPolity(string pName, PolityState pState,
            PolityAuthority pAuthority, long pHolderId, long pFounderId)
        {
            Check(pName + "· authority", pState.Authority == pAuthority);
            Check(pName + "· holder", pState.ProvisionalHolderId == pHolderId);
            Check(pName + "· founder", pState.DynastyFounderId == pFounderId);
        }
    }
}
