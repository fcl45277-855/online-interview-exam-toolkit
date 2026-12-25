(function (action, conversationId, png, target) {
    "use strict";
    if (typeof target !== "string" || !target.trim()) return "wrongTitle";
    const prompt = "解释一下图片";
    const pathMatches = path =>
        path === "/c/" + conversationId || path === "/c/" + conversationId + "/" ||
        /^\/g\/[^/]+\/c\/[^/]+\/?$/.test(path) && path.split("/")[4] === conversationId;
    if (location.origin !== "https://chatgpt.com" || !pathMatches(location.pathname)) return "wrong";
    const visible = element => !!element && element.getClientRects().length > 0;
    const find = (root, selector) => Array.from(root.querySelectorAll(selector)).find(visible);
    const titled = document.title.trim() === target ||
        document.title.split(/\s+[-–—|]\s+/).some(part => part.trim() === target) ||
        [...document.querySelectorAll("a[aria-current=page],a[data-active=true]")].some(link =>
            link.origin === location.origin && pathMatches(link.pathname) && link.textContent.trim() === target);
    if (find(document, '[data-testid="login-button"],[data-testid="signup-button"]')) return "login";
    if (!titled) return "wrongTitle";

    const editors = [...document.querySelectorAll('#prompt-textarea[contenteditable=true],textarea#prompt-textarea,form .ProseMirror[contenteditable=true][role=textbox]')]
        .filter(e => visible(e) && !e.closest('[data-user-message-bubble],[data-message-author-role],[data-turn-key]'));
    if (editors.length !== 1) return "waiting";
    const composer = editors[0];
    const box = composer.closest("form") || composer.closest('[data-type="unified-composer"]');
    if (!box) return "waiting";
    const text = () => {
        if (composer.tagName === "TEXTAREA") return composer.value.trim();
        const copy = composer.cloneNode(true);
        copy.querySelectorAll('[data-placeholder][data-empty-paragraph] > .ProseMirror-widget[contenteditable=false][aria-hidden=true]').forEach(node => node.remove());
        return copy.textContent.replace(/[\u200b\ufeff]/g, "").trim();
    };
    const currentReply = () => find(document, 'button[data-testid="stop-button"],button[aria-label="Stop streaming"],button[aria-label="停止生成"],form button[aria-label="停止"],form button[aria-label="Stop"],form button[aria-label*="停止回复"]');
    const attachment = () => find(box, [
        'button[aria-label*="Remove" i]', 'button[aria-label*="移除"]', 'button[aria-label*="删除附件"]',
        'button[aria-label*="删除文件"]','button[aria-label*="删除图片"]','button[aria-label="删除"]','button[aria-label*="取消上传"]',
        '[data-testid*="remove-file"]','[data-testid*="remove-attachment"]',
        'img[src^="blob:"]:not(.ProseMirror-separator)','img[src^="data:image/"]:not(.ProseMirror-separator)','[data-testid="attachment-preview"]'
    ].join(","));
    const send = () => find(box, 'button[data-testid="send-button"],button[type=submit][aria-label="发送"],button[type=submit][aria-label="发送消息"],button[type=submit][aria-label="Send"],button[type=submit][aria-label="Send message"],button#composer-submit-button[aria-label*="Send" i],button#composer-submit-button[aria-label*="发送"]');
    const enabled = element => element && !element.disabled && element.getAttribute("aria-disabled") !== "true";
    const messageList = () => Array.from(document.querySelectorAll('[data-message-author-role="user"],[data-user-message-bubble]'));
    const messageId = e => e.getAttribute("data-message-id") || e.closest("[data-turn-key]")?.getAttribute("data-turn-key") || null;
    const key = "__enterShotRequest";
    if (action === "confirmed") {
        const state = window[key];
        if (!state) return "unknown";
        const items = messageList();
        const last = items[items.length-1];
        if (state.clicked && last && (items.length > state.count || messageId(last) !== state.previous)
            && last.innerText.includes(prompt) && !text()) {
            delete window[key];
            return "sent";
        }
        return "pending";
    }
    if (currentReply()) return "busy";
    if (find(document, '[role="dialog"][aria-modal="true"]')) return "dialog";
    // Scope model verification to the current composer, never to the conversation transcript.
    if (action === "ready" || action === "attach" || action === "send") {
        const model = find(box, 'button[aria-label="选择 ChatGPT 模型"],button[aria-label="Select ChatGPT model" i],button[aria-label="Choose ChatGPT model" i],button[aria-label="Select model" i]');
        if (!model || model.getAttribute("aria-expanded") === "true") return "modelWaiting";
        const label = model.innerText.replace(/\s+/g, " ").trim();
        if (!/^(?:GPT[- ]?)?6\.3 Astra (?:中|Medium)$/i.test(label)) return "modelMismatch";
    }
    if (action === "ready" || action === "attach") {
        if (text() || attachment()) return "draft";
        if (action === "ready") return "ready";
        const bytes = Uint8Array.from(atob(png), ch => ch.charCodeAt(0));
        const transfer = new DataTransfer();
        const file = new File([bytes], "screenshot-" + Date.now() + ".png", {type:"image/png"});
        transfer.items.add(file);
        const previous = messageList();
        window[key] = {
            editor: composer, count: previous.length, clicked:false,
            previous: previous.length ? messageId(previous[previous.length-1]) : null
        };
        composer.focus();
        composer.dispatchEvent(new ClipboardEvent("paste", {
            bubbles:true, cancelable:true, composed:true, clipboardData:transfer
        }));
        return "attaching";
    }
    const state = window[key];
    if (!state || state.editor !== composer || state.clicked) return "changed";
    if (action === "fill") {
        if (text()) return "draft";
        if (!attachment()) return "pending";
        composer.focus();
        if (composer.tagName === "TEXTAREA") {
            Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,"value").set.call(composer, prompt);
            composer.dispatchEvent(new Event("input", { bubbles:true }));
        } else {
            document.execCommand("insertText", false, prompt);
        }
        return text() === prompt ? "filled" : "changed";
    }
    if (action === "send") {
        if (text() !== prompt || !attachment()) return "changed";
        if (find(box, '[role=alert], [data-testid="upload-error"]')) return "failed";
        if (find(box, '[aria-busy=true],[role=progressbar],.animate-spin')) return "pending";
        const button = send();
        if (!enabled(button)) return "pending";
        state.clicked = true;
        button.click();
        return "clicked";
    }
    return "unknown";
})
