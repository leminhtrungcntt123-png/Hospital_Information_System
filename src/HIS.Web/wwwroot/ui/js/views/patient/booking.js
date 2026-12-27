const patientAppointmentsState = {
    status: 'idle', // idle | loading | ready | error
    items: [],
    error: '',
    cancellingId: null,
};

const patientNotificationsState = {
    status: 'idle',
    unreadCount: 0,
    items: [],
    error: '',
    marking: false,
};

function parsePortalWallParts(value) {
    if (!value) return null;
    const match = String(value).match(/^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?/);
    if (match) {
        return {
            year: match[1],
            month: match[2],
            day: match[3],
            hour: match[4] ?? null,
            minute: match[5] ?? null,
        };
    }
    const d = new Date(value);
    if (isNaN(d.getTime())) return null;
    return {
        year: String(d.getFullYear()),
        month: String(d.getMonth() + 1).padStart(2, '0'),
        day: String(d.getDate()).padStart(2, '0'),
        hour: String(d.getHours()).padStart(2, '0'),
        minute: String(d.getMinutes()).padStart(2, '0'),
    };
}

function formatPortalTime(value) {
    const p = parsePortalWallParts(value);
    if (!p || p.hour === null) return '';
    return `${p.hour}:${p.minute}`;
}

function formatPortalDate(value) {
    const p = parsePortalWallParts(value);
    if (!p) return value ? String(value) : '—';
    return `${p.day}/${p.month}/${p.year}`;
}

function formatPortalDateTime(value) {
    if (!value) return 'Chưa xếp giờ';
    const p = parsePortalWallParts(value);
    if (!p) return String(value);
    const dateStr = `${p.day}/${p.month}/${p.year}`;
    return p.hour !== null ? `${p.hour}:${p.minute} · ${dateStr}` : dateStr;
}

function formatPortalSlotRange(startTime, endTime) {
    if (!startTime) return '';
    const startStr = formatPortalTime(startTime);
    const endStr = endTime ? formatPortalTime(endTime) : '';
    const dateStr = formatPortalDate(startTime);
    return endStr ? `${startStr} – ${endStr} · ${dateStr}` : `${startStr} · ${dateStr}`;
}

function openAppointmentDetailModal(appointmentId) {
    const item = patientAppointmentsState.items.find((a) => Number(a.id) === Number(appointmentId));
    if (!item) return;

    const timeRange = item.startTime
        ? `${formatPortalTime(item.startTime)}${item.endTime ? ' – ' + formatPortalTime(item.endTime) : ''}`
        : 'Chưa xếp giờ';
    const examDate = item.startTime ? formatPortalDate(item.startTime) : 'Cần đặt lại';
    const dobText = item.patientDateOfBirth ? formatPortalDate(item.patientDateOfBirth) : '—';

    const rows = [
        ['Mã lịch hẹn', `<strong style="color:#007d9f; font-size:16px;">${esc(item.appointmentCode)}</strong>`],
        ['Trạng thái', `<span class="${appointmentBadgeClass(item.statusId)}">${esc(item.statusName)}</span>`],
        ['Ngày khám', `<strong>${esc(examDate)}</strong>`],
        ['Giờ khám', `<strong style="color:#007d9f;">${esc(timeRange)}</strong>`],
        ['Chuyên khoa', esc(item.departmentName || '—')],
        ['Bác sĩ phụ trách', `<strong>${esc(item.doctorName || 'Chưa phân công')}</strong>`],
        ['Phòng khám', esc(item.roomNumber || '—')],
        ['Người khám', `<strong>${esc(item.patientName || '—')}</strong>`],
        ['Ngày sinh', esc(dobText)],
        ['Số điện thoại', esc(item.patientPhone || '—')],
        ['Email nhận thông báo', esc(item.contactEmail || '—')],
    ];

    if (item.queueNumber) {
        rows.push(['Số thứ tự tiếp nhận', `<strong>${esc(item.queueNumber)}</strong>`]);
    }
    rows.push(['Lý do khám / Triệu chứng', esc(item.reason || 'Không có')]);
    rows.push(['Thời gian đặt lịch', esc(formatPortalDateTime(item.createdAt))]);

    const bodyHtml = `
        <div style="display:flex; gap:14px; align-items:center; justify-content:space-between; flex-wrap:wrap; background:#f8fcfe; border:1px solid #cbe4ee; border-radius:10px; padding:12px 14px; margin-bottom:12px;">
            <div>
                <div style="font-size:12px; color:#557185; font-weight:600;">MÃ LỊCH HẸN · NHÁNH A</div>
                <div style="font-size:20px; font-weight:800; color:#007d9f; letter-spacing:0.5px;">${esc(item.appointmentCode)}</div>
                <div style="font-size:12px; color:#4b677a; margin-top:4px;">Quét mã QR tại quầy lễ tân để check-in nhanh</div>
            </div>
            <div id="apptDetailQrBox" style="min-width:124px; min-height:124px; display:flex; align-items:center; justify-content:center; background:#fff; border:1px solid #d5eaf3; border-radius:8px; padding:6px;">
                <span style="font-size:12px; color:#627d92;">Đang tải QR…</span>
            </div>
        </div>
        <div style="background:#f0f8fb; border:1px solid #d5eaf3; border-radius:10px; padding:14px 16px; margin-bottom:12px;">
            <dl style="display:grid; grid-template-columns:160px 1fr; gap:8px 14px; margin:0; font-size:14px;">
                ${rows
                    .map(
                        ([label, val]) =>
                            `<dt style="color:#4b677a; font-weight:600; margin:0;">${label}</dt><dd style="margin:0; color:#15334d;">${val}</dd>`,
                    )
                    .join('')}
            </dl>
        </div>
        <div style="background:#fff8e6; border:1px solid #f0d080; border-radius:8px; padding:10px 12px; font-size:12.5px; color:#6b4b00;">
            <strong>Lưu ý tiếp nhận:</strong> Vui lòng có mặt <strong>trước giờ khám 15 phút</strong>, mang theo CCCD / thẻ BHYT (nếu có). Check-in <strong>trễ quá 15 phút</strong> sẽ chuyển sang luồng trực tiếp (nhánh B).
        </div>
    `;

    const footerHtml = `
        ${
            item.canReschedule
                ? `<button type="button" class="btn primary" onclick="closeModal(); openRescheduleModal(${item.id})">Đổi lịch</button>`
                : ''
        }
        ${
            item.canCancel
                ? `<button type="button" class="btn outline" onclick="closeModal(); cancelPatientAppointment(${item.id}, '${esc(item.appointmentCode)}')">Hủy lịch</button>`
                : ''
        }
        <button type="button" class="btn outline" onclick="closeModal()">Đóng</button>
    `;

    openModal(`Phiếu khám & QR · ${item.appointmentCode}`, bodyHtml, footerHtml);
    loadAppointmentQrIntoModal(item.id, item.appointmentCode);
}

async function loadAppointmentQrIntoModal(appointmentId, code) {
    const box = document.getElementById('apptDetailQrBox');
    if (!box) return;
    try {
        const baseUrl = config.appointmentQrUrl || '/Patient/MyAppointments/Qr';
        const url = `${baseUrl}?id=${encodeURIComponent(appointmentId)}`;
        const res = await fetch(url, { credentials: 'same-origin', cache: 'no-store' });
        const body = await res.json();
        if (!res.ok || !body.qrCodeDataUri) throw new Error(body.message || 'Không tải được mã QR.');
        box.innerHTML = `<img src="${esc(body.qrCodeDataUri)}" alt="QR ${esc(code)}" width="120" height="120" style="display:block;" />`;
    } catch {
        box.innerHTML = `<span style="font-size:11px; color:#8ba2b1;">Không tải được QR</span>`;
    }
}

const rescheduleState = {
    appointment: null,
    dates: [],
    selectedDate: '',
    slots: [],
    selectedSlotKey: '',
    loadingDates: false,
    loadingSlots: false,
    submitting: false,
    error: '',
};

function openRescheduleModal(appointmentId) {
    const item = patientAppointmentsState.items.find((a) => Number(a.id) === Number(appointmentId));
    if (!item || !item.doctorId) {
        alert('Không xác định được bác sĩ của lịch hẹn để đổi lịch.');
        return;
    }

    rescheduleState.appointment = item;
    rescheduleState.dates = [];
    rescheduleState.selectedDate = '';
    rescheduleState.slots = [];
    rescheduleState.selectedSlotKey = '';
    rescheduleState.loadingDates = true;
    rescheduleState.loadingSlots = false;
    rescheduleState.submitting = false;
    rescheduleState.error = '';

    renderRescheduleModal();
    loadRescheduleDates();
}

function renderRescheduleModal() {
    const st = rescheduleState;
    const item = st.appointment;
    if (!item) return;

    const currentRange = item.startTime ? formatPortalSlotRange(item.startTime, item.endTime) : 'Chưa xếp giờ';
    const remainingTurns = Math.max(0, (item.maxReschedules ?? 2) - (item.rescheduleCount ?? 0));

    const datesHtml = st.loadingDates
        ? '<p style="font-size:13px; color:#627d92;">Đang tải các ngày khám còn chỗ…</p>'
        : st.dates.length === 0
            ? '<p style="font-size:13px; color:#8a4b00;">Bác sĩ hiện chưa còn khung giờ trống trong thời gian tới.</p>'
            : `<div style="display:flex; flex-wrap:wrap; gap:8px;">${st.dates
                  .map(
                      (iso) =>
                          `<button type="button" class="btn ${st.selectedDate === iso ? 'primary' : 'outline'}" style="padding:6px 12px; font-size:13px;" onclick="selectRescheduleDate('${esc(iso)}')">${esc(formatPortalDate(iso))}</button>`,
                  )
                  .join('')}</div>`;

    const slotsHtml = !st.selectedDate
        ? ''
        : st.loadingSlots
            ? '<p style="font-size:13px; color:#627d92; margin-top:10px;">Đang tải khung giờ trống…</p>'
            : st.slots.length === 0
                ? '<p style="font-size:13px; color:#8a4b00; margin-top:10px;">Ngày đã chọn không còn khung giờ đặt trước (Nhánh A).</p>'
                : `<div style="display:flex; flex-wrap:wrap; gap:8px; margin-top:8px;">${st.slots
                      .map((slot) => {
                          const key = `${slot.scheduleId}|${slot.startTime}`;
                          const active = st.selectedSlotKey === key;
                          return `<button type="button" class="btn ${active ? 'primary' : 'outline'}" style="padding:7px 12px; font-size:13px;" onclick="selectRescheduleSlot('${esc(key)}')">${esc(formatPortalTime(slot.startTime))} <small>(còn ${esc(slot.remaining)})</small></button>`;
                      })
                      .join('')}</div>`;

    const bodyHtml = `
        <div style="background:#f0f8fb; border:1px solid #d5eaf3; border-radius:8px; padding:10px 14px; margin-bottom:12px; font-size:13.5px;">
            <div><strong>Mã lịch:</strong> ${esc(item.appointmentCode)} · <strong>BS:</strong> ${esc(item.doctorName)}</div>
            <div><strong>Lịch hiện tại:</strong> ${esc(currentRange)}</div>
            <div style="color:#4b677a; font-size:12.5px; margin-top:4px;">Số lần đổi còn lại: <strong>${remainingTurns}</strong>/${item.maxReschedules ?? 2}</div>
        </div>
        ${st.error ? `<div class="notice error" role="alert" style="margin-bottom:10px;">${esc(st.error)}</div>` : ''}
        <div style="margin-bottom:12px;">
            <div style="font-weight:700; margin-bottom:6px; color:#15334d;">1. Chọn ngày khám mới</div>
            ${datesHtml}
        </div>
        <div>
            <div style="font-weight:700; margin-bottom:6px; color:#15334d;">2. Chọn khung giờ mới</div>
            ${slotsHtml || '<p style="font-size:13px; color:#627d92;">Vui lòng chọn ngày khám để xem khung giờ trống.</p>'}
        </div>
    `;

    const footerHtml = `
        <button type="button" class="btn outline" onclick="closeModal()">Hủy</button>
        <button type="button" class="btn primary" onclick="submitRescheduleAppointment()" ${!st.selectedSlotKey || st.submitting ? 'disabled' : ''}>
            ${st.submitting ? 'Đang cập nhật…' : 'Xác nhận đổi lịch'}
        </button>
    `;

    openModal(`Đổi lịch khám · ${item.appointmentCode}`, bodyHtml, footerHtml);
}

async function loadRescheduleDates() {
    const st = rescheduleState;
    if (!st.appointment?.doctorId) return;
    try {
        const base = config.bookingAvailableDatesUrl || '/Booking/AvailableDates';
        const res = await fetch(`${base}?doctorId=${encodeURIComponent(st.appointment.doctorId)}&days=14`, {
            credentials: 'same-origin',
            cache: 'no-store',
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không tải được ngày khám.');
        st.dates = Array.isArray(body.dates) ? body.dates : [];
        st.loadingDates = false;
        if (st.dates.length > 0) {
            st.selectedDate = st.dates[0];
            renderRescheduleModal();
            await loadRescheduleSlots();
            return;
        }
    } catch (err) {
        st.loadingDates = false;
        st.error = err.message;
    }
    renderRescheduleModal();
}

function selectRescheduleDate(iso) {
    rescheduleState.selectedDate = iso;
    rescheduleState.selectedSlotKey = '';
    rescheduleState.slots = [];
    rescheduleState.error = '';
    loadRescheduleSlots();
}

async function loadRescheduleSlots() {
    const st = rescheduleState;
    if (!st.appointment?.doctorId || !st.selectedDate) return;
    st.loadingSlots = true;
    renderRescheduleModal();
    try {
        const base = config.bookingSlotsUrl || '/Booking/Slots';
        const res = await fetch(
            `${base}?doctorId=${encodeURIComponent(st.appointment.doctorId)}&date=${encodeURIComponent(st.selectedDate)}`,
            { credentials: 'same-origin', cache: 'no-store' },
        );
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không tải được khung giờ trống.');
        st.slots = Array.isArray(body.slots) ? body.slots : [];
    } catch (err) {
        st.error = err.message;
    } finally {
        st.loadingSlots = false;
        renderRescheduleModal();
    }
}

function selectRescheduleSlot(key) {
    rescheduleState.selectedSlotKey = key;
    rescheduleState.error = '';
    renderRescheduleModal();
}

async function submitRescheduleAppointment() {
    const st = rescheduleState;
    if (!st.appointment || !st.selectedSlotKey || st.submitting) return;
    const [scheduleIdStr, startTime] = st.selectedSlotKey.split('|');
    const newScheduleId = Number(scheduleIdStr);
    if (!newScheduleId || !startTime) return;

    st.submitting = true;
    st.error = '';
    renderRescheduleModal();
    try {
        const csrf = document.querySelector('[name="__RequestVerificationToken"]')?.value || '';
        const res = await fetch(config.rescheduleAppointmentUrl || '/Patient/MyAppointments/Reschedule', {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                RequestVerificationToken: csrf,
            },
            body: JSON.stringify({
                appointmentId: st.appointment.id,
                newScheduleId,
                newStartTime: startTime,
            }),
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không thể đổi lịch khám.');
        closeModal();
        await loadPatientAppointments();
    } catch (err) {
        st.submitting = false;
        st.error = err.message;
        renderRescheduleModal();
    }
}

function appointmentBadgeClass(statusId) {
    switch (Number(statusId)) {
        case 2:
        case 3:
        case 4:
        case 5:
            return 'badge ok';
        case 6:
            return 'badge';
        case 10:
            return 'badge warn';
        case 7:
        case 8:
        case 9:
            return 'badge danger';
        default:
            return 'badge';
    }
}

function ensurePatientAppointments() {
    if (!config.authenticated || patientAppointmentsState.status !== 'idle') return;
    loadPatientAppointments();
}

async function loadPatientAppointments() {
    patientAppointmentsState.status = 'loading';
    patientAppointmentsState.error = '';
    render();
    try {
        const res = await fetch(config.myAppointmentsUrl || '/Patient/MyAppointments/List', {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json' },
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không tải được danh sách lịch hẹn.');
        patientAppointmentsState.items = Array.isArray(body.items) ? body.items : [];
        patientAppointmentsState.status = 'ready';
    } catch (err) {
        patientAppointmentsState.status = 'error';
        patientAppointmentsState.error = err.message;
    }
    render();
}

async function cancelPatientAppointment(appointmentId, code) {
    if (patientAppointmentsState.cancellingId) return;
    if (!confirm(`Bạn có chắc muốn hủy lịch hẹn ${code || ''} không?`)) return;

    patientAppointmentsState.cancellingId = appointmentId;
    patientAppointmentsState.error = '';
    render();
    try {
        const csrf = document.querySelector('[name="__RequestVerificationToken"]')?.value || '';
        const res = await fetch(config.cancelAppointmentUrl || '/Patient/MyAppointments/Cancel', {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                RequestVerificationToken: csrf,
            },
            body: JSON.stringify({ appointmentId }),
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không thể hủy lịch hẹn.');
        await loadPatientAppointments();
    } catch (err) {
        patientAppointmentsState.error = err.message;
    } finally {
        patientAppointmentsState.cancellingId = null;
        render();
    }
}

function appointmentsPage() {
    ensurePatientAppointments();
    const s = patientAppointmentsState;
    let content = '';
    if (s.status === 'loading') {
        content = `<div class="card"><p style="padding:20px;">Đang tải danh sách lịch hẹn…</p></div>`;
    } else if (s.status === 'error') {
        content = `<div class="notice error" role="alert">${esc(s.error)} <button type="button" class="btn outline" onclick="loadPatientAppointments()">Thử lại</button></div>`;
    } else if (!s.items.length) {
        content = `<section class="card">${empty('Chưa có lịch hẹn nào', 'Hãy đặt lịch khám mới để theo dõi tại đây.', link('Đặt lịch khám', 'public/booking', 'plus', 'btn primary'))}</section>`;
    } else {
        content = `<section class="card">
            <header class="card-header"><h2>Danh sách lịch hẹn (${s.items.length})</h2>
                <button type="button" class="btn outline" onclick="loadPatientAppointments()">${icon('refresh')}Làm mới</button>
            </header>
            ${s.error ? `<div class="notice error" role="alert">${esc(s.error)}</div>` : ''}
            <div class="table-wrap"><table><thead><tr>
                <th scope="col">Mã lịch</th>
                <th scope="col">Người khám</th>
                <th scope="col">Bác sĩ / Phòng</th>
                <th scope="col">Ngày giờ</th>
                <th scope="col">Trạng thái</th>
                <th scope="col">Thao tác</th>
            </tr></thead><tbody>
                ${s.items
                    .map(
                        (a) => `<tr>
                    <td><strong>${esc(a.appointmentCode)}</strong></td>
                    <td>${esc(a.patientName)}</td>
                    <td>${esc(a.doctorName)}<br /><small class="text-muted">${esc(a.departmentName)} · Phòng ${esc(a.roomNumber)}</small></td>
                    <td>${a.startTime ? esc(formatPortalSlotRange(a.startTime, a.endTime)) : '<em>Cần đặt lại</em>'}</td>
                    <td><span class="${appointmentBadgeClass(a.statusId)}">${esc(a.statusName)}</span></td>
                    <td>
                        <div style="display:flex; gap:6px; flex-wrap:wrap; align-items:center;">
                            <button type="button" class="btn outline" onclick="openAppointmentDetailModal(${a.id})">${icon('eye')}Chi tiết &amp; QR</button>
                            ${a.canReschedule ? `<button type="button" class="btn primary" onclick="openRescheduleModal(${a.id})">Đổi lịch</button>` : ''}
                            ${a.canCancel ? `<button type="button" class="btn outline" onclick="cancelPatientAppointment(${a.id}, '${esc(a.appointmentCode)}')" ${s.cancellingId === a.id ? 'disabled' : ''}>${s.cancellingId === a.id ? 'Đang hủy…' : 'Hủy lịch'}</button>` : ''}
                            ${Number(a.statusId) === 10 && !a.canReschedule ? link('Đặt lại', 'public/booking', 'calendar', 'btn primary') : ''}
                        </div>
                    </td>
                </tr>`,
                    )
                    .join('')}
            </tbody></table></div>
        </section>`;
    }

    return `${heading('Lịch hẹn của tôi', 'Theo dõi trạng thái lịch khám và thông tin tiếp nhận.', link('Đặt lịch khám', 'public/booking', 'plus', 'btn primary'))}${content}`;
}

function ensurePatientNotifications() {
    if (!config.authenticated || patientNotificationsState.status !== 'idle') return;
    loadPatientNotifications();
}

async function loadPatientNotifications() {
    patientNotificationsState.status = 'loading';
    patientNotificationsState.error = '';
    render();
    try {
        const res = await fetch(config.notificationsUrl || '/Patient/Notifications/List', {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json' },
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không tải được thông báo.');
        patientNotificationsState.unreadCount = body.unreadCount || 0;
        patientNotificationsState.items = Array.isArray(body.items) ? body.items : [];
        patientNotificationsState.status = 'ready';
    } catch (err) {
        patientNotificationsState.status = 'error';
        patientNotificationsState.error = err.message;
    }
    render();
}

async function markPatientNotificationsRead(notificationId = null) {
    if (patientNotificationsState.marking) return;
    patientNotificationsState.marking = true;
    render();
    try {
        const csrf = document.querySelector('[name="__RequestVerificationToken"]')?.value || '';
        const res = await fetch(config.markNotificationReadUrl || '/Patient/Notifications/MarkRead', {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                RequestVerificationToken: csrf,
            },
            body: JSON.stringify({ notificationId }),
        });
        if (res.ok) {
            await loadPatientNotifications();
        }
    } finally {
        patientNotificationsState.marking = false;
        render();
    }
}

function notificationsPage() {
    ensurePatientNotifications();
    const s = patientNotificationsState;
    const markAllBtn = s.unreadCount > 0
        ? `<button type="button" class="btn outline" onclick="markPatientNotificationsRead(null)" ${s.marking ? 'disabled' : ''}>${icon('check')}Đánh dấu tất cả đã đọc (${s.unreadCount})</button>`
        : `<button type="button" class="btn outline" onclick="loadPatientNotifications()">${icon('refresh')}Làm mới</button>`;

    let content = '';
    if (s.status === 'loading') {
        content = `<div class="card"><p style="padding:20px;">Đang tải thông báo…</p></div>`;
    } else if (s.status === 'error') {
        content = `<div class="notice error" role="alert">${esc(s.error)} <button type="button" class="btn outline" onclick="loadPatientNotifications()">Thử lại</button></div>`;
    } else if (!s.items.length) {
        content = `<section class="card">${empty('Chưa có thông báo', 'Các cập nhật về lịch hẹn hoặc thay đổi ca khám sẽ hiển thị tại đây.')}</section>`;
    } else {
        content = `<section class="card">
            <header class="card-header"><h2>Thông báo của bạn (${s.items.length})</h2></header>
            <div class="table-wrap"><table><thead><tr>
                <th scope="col">Thời gian</th>
                <th scope="col">Nội dung</th>
                <th scope="col">Trạng thái</th>
            </tr></thead><tbody>
                ${s.items
                    .map(
                        (n) => `<tr style="${n.isRead ? '' : 'background:#f0f8fb;'}">
                    <td>${esc(formatPortalDateTime(n.createdAt))}</td>
                    <td><strong>${esc(n.title)}</strong><br /><span>${esc(n.content || '')}</span></td>
                    <td>
                        ${n.isRead
                            ? '<span class="badge">Đã đọc</span>'
                            : `<button type="button" class="btn outline" onclick="markPatientNotificationsRead(${n.id})">Chưa đọc · Đánh dấu</button>`}
                    </td>
                </tr>`,
                    )
                    .join('')}
            </tbody></table></div>
        </section>`;
    }

    return `${heading('Thông báo', 'Theo dõi cập nhật về lịch hẹn và hồ sơ của bạn.', markAllBtn)}${content}`;
}
