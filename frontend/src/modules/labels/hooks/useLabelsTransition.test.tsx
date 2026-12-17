// @vitest-environment jsdom
import { act, cleanup, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useLabelsTransition } from "./useLabelsTransition";

const confirmDiscard = vi.hoisted(() => vi.fn());
vi.mock("../../../hooks/useUnsavedChangesGuard", () => ({ useDiscardConfirmation: () => confirmDiscard, releaseDiscardApproval: vi.fn() }));
let answer!: (ok: boolean) => void;
beforeEach(() => { confirmDiscard.mockReset().mockImplementation(() => new Promise(resolve => { answer = resolve; })); });
afterEach(cleanup);
describe("Labels transition lock", () => {
  it("releases once on unmount and a late answer neither runs nor unlocks a later operation", async () => {
    const lock = vi.fn(); const change = vi.fn();
    const view = renderHook(() => useLabelsTransition(false, lock));
    view.result.current(change); view.result.current(change);
    expect(confirmDiscard).toHaveBeenCalledTimes(1);
    view.unmount();
    expect(lock.mock.calls).toEqual([[true], [false]]);
    lock(true);
    await act(async () => answer(true));
    expect(change).not.toHaveBeenCalled();
    expect(lock).toHaveBeenLastCalledWith(true);
  });
  it("does not unlock an operation started by the confirmed change", async () => {
    const lock = vi.fn();
    const view = renderHook(() => useLabelsTransition(false, lock));
    view.result.current(() => { lock("later operation"); view.unmount(); });
    await act(async () => answer(true));
    expect(lock.mock.calls).toEqual([[true], [false], ["later operation"]]);
  });
});
