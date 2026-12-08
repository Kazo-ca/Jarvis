// The thread of a subject follows what is written (ADR 0026, section 7; mock-up 3): it opens on its last line,
// and a new line scrolls it down only while the user is at the bottom. Someone who scrolled up to read an older
// line is never pulled away; a button then says that new lines came, and brings them back to the bottom.
//
// Cost: no timer and no script per frame. A MutationObserver wakes on a change of the list, a scroll listener
// keeps whether the user is at the bottom.

// How close to the bottom (in pixels) still counts as "at the bottom": a line of the thread is about 30 px.
const NEAR = 48;
const threads = new WeakMap();

function atBottom(list) {
    return list.scrollHeight - list.scrollTop - list.clientHeight <= NEAR;
}

function toBottom(list, state) {
    list.scrollTop = list.scrollHeight;
    state.stuck = true;
    mark(list, state, false);
}

// The C# side shows the button from this attribute; the script only sets it.
function mark(list, state, behind) {
    if (state.behind !== behind) {
        state.behind = behind;
        list.toggleAttribute("data-thread-behind", behind);
        state.button?.toggleAttribute("hidden", !behind);
    }
}

// Called when a thread is shown: a new subject, or the same list drawn again. Goes to the bottom.
export function follow(list, button) {
    if (!list) {
        return;
    }

    let state = threads.get(list);
    if (!state) {
        state = { stuck: true, behind: false, button: null };
        state.onScroll = () => {
            state.stuck = atBottom(list);
            if (state.stuck) {
                mark(list, state, false);
            }
        };
        state.observer = new MutationObserver(() => {
            if (state.stuck) {
                list.scrollTop = list.scrollHeight;
            } else {
                mark(list, state, true);
            }
        });
        list.addEventListener("scroll", state.onScroll, { passive: true });
        state.observer.observe(list, { childList: true, subtree: true, characterData: true });
        threads.set(list, state);
    }

    if (button && state.button !== button) {
        state.button = button;
        button.addEventListener("click", () => toBottom(list, state));
    }

    state.behind = undefined;
    toBottom(list, state);
}

export function forget(list) {
    const state = list && threads.get(list);
    if (state) {
        state.observer.disconnect();
        list.removeEventListener("scroll", state.onScroll);
        threads.delete(list);
    }
}
