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
    },
    // A file made in the page (a spreadsheet of results), handed to the browser to save.
    download: function (name, type, text) {
        const url = URL.createObjectURL(new Blob([text], { type: type + ';charset=utf-8' }));
        const link = document.createElement('a');
        link.href = url;
        link.download = name;
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
    },
    copy: function (text) {
        return navigator.clipboard ? navigator.clipboard.writeText(text) : Promise.resolve();
    }
};
