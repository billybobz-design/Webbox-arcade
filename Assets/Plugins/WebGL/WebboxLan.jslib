mergeInto(LibraryManager.library, {
    $WebboxLan: {next: 0, replies: {}},

    WebboxLanRequest__deps: ['$WebboxLan'],
    WebboxLanRequest: function (actionPtr, bodyPtr) {
        const action = UTF8ToString(actionPtr);
        const body = UTF8ToString(bodyPtr);
        const id = ++WebboxLan.next;
        if (!/^(list|create|join|map|fighter|ready|start|lobby|leave|poll|sync)$/.test(action)) {
            WebboxLan.replies[id] = '';
            return id;
        }
        const controller = new AbortController();
        const timeout = setTimeout(function () { controller.abort(); }, 3000);
        const options = {
            method: body ? 'POST' : 'GET',
            mode: 'same-origin',
            redirect: 'error',
            credentials: 'omit',
            cache: 'no-store',
            signal: controller.signal
        };
        if (body) {
            options.headers = {'Content-Type': 'application/json'};
            options.body = body;
        }
        fetch('/api/lan/' + action, options).then(function (response) {
            return response.ok ? response.text() : '';
        }).then(function (reply) {
            WebboxLan.replies[id] = reply;
        }).catch(function () {
            WebboxLan.replies[id] = '';
        }).finally(function () {
            clearTimeout(timeout);
        });
        return id;
    },

    WebboxLanReceive__deps: ['$WebboxLan'],
    WebboxLanReceive: function (id) {
        const reply = WebboxLan.replies[id];
        if (reply === undefined)
            return 0;
        delete WebboxLan.replies[id];
        const size = lengthBytesUTF8(reply) + 1;
        const ptr = _malloc(size);
        stringToUTF8(reply, ptr, size);
        return ptr;
    }
});
