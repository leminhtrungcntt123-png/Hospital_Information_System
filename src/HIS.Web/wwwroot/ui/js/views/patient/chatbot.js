(() => {
    const SESSION_TOKEN_KEY = 'his_chat_session_token';
    const LOGIN_STAMP_KEY = 'his_chat_login_stamp';
    const DEFAULT_GREETING = 'Xin chào! Tôi có thể hỗ trợ bạn xem hồ sơ, lịch hẹn hoặc gợi ý chuyên khoa phù hợp.';

    const ALLOWED_INTERNAL_ROUTES = new Map([
        ['/Booking', '/Booking'],
        ['public/booking', '/Booking'],
        ['patient/booking', '/Booking'],
        ['/Patient/MyAppointments', '/Patient/MyAppointments'],
        ['patient/appointments', '/Patient/MyAppointments'],
        ['/Patient/FamilyProfiles', '/Patient/FamilyProfiles'],
        ['patient/profile', '/Patient/FamilyProfiles?tab=personal'],
        ['patient/family', '/Patient/FamilyProfiles?tab=family'],
    ]);

    function getRoot() {
        return document.getElementById('his-chatbot-root');
    }

    function appendTextElement(parent, tagName, className, text) {
        const el = document.createElement(tagName);
        if (className) el.className = className;
        el.textContent = text ?? '';
        parent.appendChild(el);
        return el;
    }

    function renderProfileCard(container, profile) {
        if (!profile || typeof profile !== 'object') return;
        const card = document.createElement('div');
        card.className = 'his-chat-card';
        appendTextElement(card, 'div', 'his-chat-card-title', 'Hồ sơ cá nhân');
        if (profile.full_name) {
            appendTextElement(card, 'div', 'his-chat-card-row', `Họ tên: ${String(profile.full_name)}`);
        }
        if (profile.date_of_birth) {
            appendTextElement(card, 'div', 'his-chat-card-row', `Ngày sinh: ${String(profile.date_of_birth)}`);
        }
        if (profile.gender) {
            appendTextElement(card, 'div', 'his-chat-card-row', `Giới tính: ${String(profile.gender)}`);
        }
        container.appendChild(card);
    }

    function renderAppointmentsByDate(container, appointmentsByDate) {
        if (!appointmentsByDate || typeof appointmentsByDate !== 'object') return;
        for (const [dateKey, group] of Object.entries(appointmentsByDate)) {
            const items = Array.isArray(group?.items) ? group.items : [];
            const card = document.createElement('div');
            card.className = 'his-chat-card';
            appendTextElement(card, 'div', 'his-chat-card-title', `Lịch hẹn ngày ${String(dateKey)}`);

            if (items.length === 0) {
                appendTextElement(card, 'div', 'his-chat-card-row', 'Không có lịch hẹn nào.');
            } else {
                for (const item of items) {
                    const line = [
                        item.appointment_time || '',
                        item.department_name || '',
                        item.doctor_name || '',
                        item.room_name || '',
                        item.status_name ? `(${item.status_name})` : '',
                    ]
                        .filter(Boolean)
                        .join(' · ');
                    appendTextElement(card, 'div', 'his-chat-card-row', line);
                }
            }
            container.appendChild(card);
        }
    }

    function resolveSafeInternalDraftUrl(action) {
        if (!action || typeof action !== 'object') return null;
        const rawRoute = String(action.route || action.target || action.path || '').trim();
        const basePath = ALLOWED_INTERNAL_ROUTES.get(rawRoute);
        if (!basePath) return null;

        const url = new URL(basePath, window.location.origin);
        if (url.origin !== window.location.origin) return null;

        const params = action.params && typeof action.params === 'object' ? action.params : action.draft;
        if (params && typeof params === 'object') {
            for (const key of ['doctorId', 'department', 'date', 'reason']) {
                if (params[key] !== undefined && params[key] !== null && String(params[key]).trim() !== '') {
                    url.searchParams.set(key, String(params[key]).trim());
                }
            }
        }
        return url.pathname + url.search;
    }

    function renderSuggestedActions(container, actions) {
        if (!Array.isArray(actions) || actions.length === 0) return;
        const validButtons = [];
        for (const action of actions) {
            const safeUrl = resolveSafeInternalDraftUrl(action);
            if (!safeUrl) continue;
            const label = String(action.label || action.title || 'Điền nháp biểu mẫu');
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'his-chat-action-btn';
            btn.textContent = label;
            btn.addEventListener('click', () => {
                // Chỉ điền nháp form qua route nội bộ cho phép; người dùng tự xác nhận trước khi lưu.
                window.location.assign(safeUrl);
            });
            validButtons.push(btn);
        }

        if (validButtons.length > 0) {
            const wrap = document.createElement('div');
            wrap.className = 'his-chat-actions';
            for (const btn of validButtons) wrap.appendChild(btn);
            container.appendChild(wrap);
        }
    }

    function appendUserMessage(messagesEl, text) {
        const msg = document.createElement('div');
        msg.className = 'his-chat-msg his-chat-msg--user';
        appendTextElement(msg, 'div', 'his-chat-bubble', text);
        messagesEl.appendChild(msg);
        messagesEl.scrollTop = messagesEl.scrollHeight;
    }

    function appendBotResponse(messagesEl, payload) {
        const msg = document.createElement('div');
        msg.className = 'his-chat-msg his-chat-msg--bot';
        appendTextElement(msg, 'div', 'his-chat-bubble', String(payload?.answer || ''));

        const privateData = payload?.private_data;
        if (privateData && typeof privateData === 'object') {
            renderProfileCard(msg, privateData.profile);
            renderAppointmentsByDate(msg, privateData.appointments_by_date);
        }

        renderSuggestedActions(msg, payload?.suggested_actions);
        messagesEl.appendChild(msg);
        messagesEl.scrollTop = messagesEl.scrollHeight;
    }

    function resetMessages(messagesEl) {
        messagesEl.replaceChildren();
        appendBotResponse(messagesEl, { answer: DEFAULT_GREETING });
    }

    function initTabSessionToken(root) {
        const loginStamp = root.dataset.loginStamp || '';
        const initialToken = root.dataset.sessionToken || '';
        try {
            const storedStamp = window.sessionStorage.getItem(LOGIN_STAMP_KEY);
            const storedToken = window.sessionStorage.getItem(SESSION_TOKEN_KEY);
            if (storedStamp === loginStamp && storedToken) {
                return storedToken;
            }
            window.sessionStorage.setItem(LOGIN_STAMP_KEY, loginStamp);
            window.sessionStorage.setItem(SESSION_TOKEN_KEY, initialToken);
        } catch {
            // Bỏ qua nếu trình duyệt chặn sessionStorage
        }
        return initialToken;
    }

    function saveTabSessionToken(loginStamp, token) {
        try {
            window.sessionStorage.setItem(LOGIN_STAMP_KEY, loginStamp);
            window.sessionStorage.setItem(SESSION_TOKEN_KEY, token);
        } catch {
            // Bỏ qua nếu trình duyệt chặn sessionStorage
        }
    }

    function initPatientChatbot() {
        const root = getRoot();
        if (!root) return;

        const toggleBtn = document.getElementById('his-chatbot-toggle');
        const closeBtn = document.getElementById('his-chatbot-close');
        const newBtn = document.getElementById('his-chatbot-new');
        const panel = document.getElementById('his-chatbot-panel');
        const form = document.getElementById('his-chatbot-form');
        const input = document.getElementById('his-chatbot-input');
        const sendBtn = document.getElementById('his-chatbot-send');
        const messagesEl = document.getElementById('his-chatbot-messages');
        if (!toggleBtn || !panel || !form || !input || !sendBtn || !messagesEl) return;

        let currentSessionToken = initTabSessionToken(root);
        let activeGeneration = 0;
        let isSending = false;

        const getAntiforgeryToken = () => {
            const tokenInput = form.querySelector('input[name="__RequestVerificationToken"]');
            return tokenInput ? tokenInput.value : '';
        };

        const setOpen = (open) => {
            panel.hidden = !open;
            toggleBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
            if (open) input.focus();
        };

        toggleBtn.addEventListener('click', () => setOpen(panel.hidden));
        closeBtn?.addEventListener('click', () => setOpen(false));

        newBtn?.addEventListener('click', async () => {
            activeGeneration += 1;
            const gen = activeGeneration;
            isSending = false;
            sendBtn.disabled = false;
            resetMessages(messagesEl);

            const sessionUrl = root.dataset.sessionUrl || '/api/chat/session';
            try {
                const response = await fetch(sessionUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: {
                        RequestVerificationToken: getAntiforgeryToken(),
                    },
                });
                if (!response.ok || gen !== activeGeneration) return;
                const data = await response.json().catch(() => null);
                if (data?.session_token && gen === activeGeneration) {
                    currentSessionToken = data.session_token;
                    saveTabSessionToken(root.dataset.loginStamp || '', currentSessionToken);
                }
            } catch {
                // Giữ nguyên giao diện mới; lượt gửi sau sẽ dùng phiên mới nếu cần
            } finally {
                input.focus();
            }
        });

        form.addEventListener('submit', async (event) => {
            event.preventDefault();
            if (isSending) return;

            const message = input.value.trim();
            if (!message || message.length > 4000) return;

            const chatUrl = root.dataset.chatUrl || '/api/chat';
            const requestGen = activeGeneration;

            appendUserMessage(messagesEl, message);
            input.value = '';
            isSending = true;
            sendBtn.disabled = true;

            try {
                const response = await fetch(chatUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: {
                        'Content-Type': 'application/json',
                        RequestVerificationToken: getAntiforgeryToken(),
                    },
                    body: JSON.stringify({
                        message,
                        session_token: currentSessionToken,
                    }),
                });

                if (requestGen !== activeGeneration) {
                    return;
                }

                const data = await response.json().catch(() => null);
                if (!response.ok) {
                    appendBotResponse(messagesEl, {
                        answer: data?.message || 'Không thể xử lý yêu cầu lúc này. Vui lòng thử lại.',
                    });
                    return;
                }

                appendBotResponse(messagesEl, data);
            } catch {
                if (requestGen === activeGeneration) {
                    appendBotResponse(messagesEl, {
                        answer: 'Mất kết nối tới máy chủ. Vui lòng thử lại sau.',
                    });
                }
            } finally {
                if (requestGen === activeGeneration) {
                    isSending = false;
                    sendBtn.disabled = false;
                }
                input.focus();
            }
        });
    }

    window.addEventListener('DOMContentLoaded', initPatientChatbot);
})();
