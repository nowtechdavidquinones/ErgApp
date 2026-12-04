// The panel's few calls into the browser: the language chosen on this computer (or the browser's own), kept only
// here. A file of its own because the page's policy runs no inline script.
window.splitbox = {
    language: function () {
        try {
            return localStorage.getItem('splitbox-language') || navigator.language || 'es';
        } catch (error) {
            return navigator.language || 'es';
        }
    },
    chooseLanguage: function (code) {
        try {
            localStorage.setItem('splitbox-language', code);
        } catch (error) {
            // Private windows may refuse: the choice then lasts until the page closes.
        }
    },
    markLanguage: function (code) {
        document.documentElement.lang = code;
    }
};
