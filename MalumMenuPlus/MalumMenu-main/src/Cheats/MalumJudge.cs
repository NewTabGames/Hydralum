namespace MalumMenu;

// Judge cheats (Roles > Judge):
//   Enable Judge Overrule (No Tasks) - JudgePatches.cs.
//   Judge Immune (host) - cancels an overrule verdict that would exile the local player. It lives in the
//   host-side MeetingHud_CheckForEndVoting patch (MeetingHudPatches.cs), so every client gets the same result.
//
// It used to also edit the VotingComplete the local client applied. That only changed OUR screen: everyone else
// still saw us exiled, the overrule animation was skipped locally, and the exile screen could hang on black.
// As a non-host there's no way to change the real result, so Judge Immune does nothing there.
