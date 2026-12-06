let previousFocus = null;
let activeDialog = null;
let keydownHandler = null;

export function activate(dialog) {
    if (activeDialog === dialog) {
        return;
    }

    deactivate();
    previousFocus = document.activeElement;
    activeDialog = dialog;
    keydownHandler = event => {
        if (event.key !== "Tab") {
            return;
        }

        const focusable = [...dialog.querySelectorAll(
            "a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex='-1'])"
        )].filter(element => !element.hasAttribute("hidden"));
        if (focusable.length === 0) {
            event.preventDefault();
            dialog.focus();
            return;
        }

        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (event.shiftKey && (document.activeElement === first || document.activeElement === dialog)) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    };
    dialog.addEventListener("keydown", keydownHandler);
    const firstFocusable = dialog.querySelector(
        "button:not(:disabled), a[href], input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex='-1'])"
    );
    (firstFocusable ?? dialog).focus();
}

export function deactivate() {
    if (activeDialog && keydownHandler) {
        activeDialog.removeEventListener("keydown", keydownHandler);
    }

    if (previousFocus?.isConnected) {
        previousFocus.focus();
    }

    previousFocus = null;
    activeDialog = null;
    keydownHandler = null;
}
