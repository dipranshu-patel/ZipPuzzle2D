mergeInto(LibraryManager.library, {
    ZipLS_GetInt: function (keyPtr, defaultVal) {
        try {
            var val = window.localStorage.getItem(UTF8ToString(keyPtr));
            if (val === null || val === undefined || val === "") return defaultVal;
            var parsed = parseInt(val, 10);
            return isNaN(parsed) ? defaultVal : parsed;
        } catch (e) {
            return defaultVal;
        }
    },

    ZipLS_SetInt: function (keyPtr, val) {
        try {
            window.localStorage.setItem(UTF8ToString(keyPtr), String(val));
        } catch (e) {}
    },

    ZipLS_DeleteKey: function (keyPtr) {
        try {
            window.localStorage.removeItem(UTF8ToString(keyPtr));
        } catch (e) {}
    }
});