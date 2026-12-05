(function () {
    const storageKey = "internhub-theme";
    const root = document.documentElement;

    function systemTheme() {
        return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
    }

    function storedTheme() {
        try {
            const value = window.localStorage.getItem(storageKey);
            return value === "light" || value === "dark" ? value : null;
        } catch {
            return null;
        }
    }

    function applyTheme(theme, persist) {
        const nextTheme = theme === "dark" ? "dark" : "light";
        root.dataset.theme = nextTheme;

        if (persist) {
            try {
                window.localStorage.setItem(storageKey, nextTheme);
            } catch {
                // Storage can be unavailable in private or restricted browser contexts.
            }
        }

        return nextTheme;
    }

    const initialTheme = applyTheme(storedTheme() || systemTheme(), false);

    window.internHubTheme = {
        getCurrent: function () {
            return root.dataset.theme || initialTheme;
        },
        set: function (theme) {
            return applyTheme(theme, true);
        }
    };
})();
