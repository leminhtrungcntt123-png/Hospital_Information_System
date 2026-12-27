let patientProfilesState = {
    loaded: false,
    loading: false,
    error: '',
    selfProfile: null,
    relatives: [],
    accountEmail: '',
    username: '',
    avatarPreview: null,
    savingPersonal: false,
    savePersonalMessage: '',
    relativeError: '',
};

async function ensurePatientProfiles() {
    if (patientProfilesState.loaded || patientProfilesState.loading) return;
    patientProfilesState.loading = true;
    try {
        const response = await fetch(config.profilesUrl || '/Patient/FamilyProfiles/Profiles', {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json' },
        });
        if (!response.ok) throw new Error('Chưa tải được thông tin hồ sơ.');
        const data = await response.json();
        patientProfilesState.selfProfile = data.selfProfile || {
            fullName: config.displayName || '',
            phoneNumber: '',
            dateOfBirth: '',
            gender: 0,
            address: '',
            email: data.accountEmail || config.userEmail || '',
        };
        patientProfilesState.relatives = Array.isArray(data.relatives) ? data.relatives : [];
        patientProfilesState.accountEmail = data.accountEmail || config.userEmail || '';
        patientProfilesState.username = data.username || '';
        patientProfilesState.loaded = true;
        render();
    } catch (err) {
        patientProfilesState.error = err.message;
    } finally {
        patientProfilesState.loading = false;
    }
}

function patientAccountShell(activeTab, contentHtml) {
    ensurePatientProfiles();
    return `<div class="hospital-portal patient-account-page">
        <nav class="account-breadcrumb" aria-label="Đường dẫn">
            <a href="#/public/home">${icon('building')} Trang chủ</a>
            <span class="sep">/</span>
            <span>Tài khoản</span>
            <span class="sep">/</span>
            <strong>${activeTab === 'personal' ? 'Thông tin cá nhân' : 'Thông tin người thân'}</strong>
        </nav>
        <div class="account-page-header">
            <h1>Tài khoản</h1>
            <p>Cập nhật thông tin cá nhân và quản lý các thành viên gia đình.</p>
        </div>
        <div class="account-page-layout">
            <aside class="account-sidebar">
                <nav class="account-sidebar-nav">
                    <a href="#/patient/profile" class="account-nav-btn ${activeTab === 'personal' ? 'active' : ''}" data-route="patient/profile">
                        ${icon('user')}<span>Thông tin cá nhân</span>
                    </a>
                    <a href="#/patient/family" class="account-nav-btn ${activeTab === 'family' ? 'active' : ''}" data-route="patient/family">
                        ${icon('users')}<span>Thông tin người thân</span>
                    </a>
                </nav>
            </aside>
            <section class="account-content card">
                ${contentHtml}
            </section>
        </div>
    </div>`;
}

function personalProfilePage() {
    const s = patientProfilesState;
    const p = s.selfProfile || {};
    const avatarSrc = s.avatarPreview;

    const formHtml = `
        <div class="account-content-header">
            <h2>Thông tin cá nhân</h2>
        </div>
        ${s.savePersonalMessage ? `<div class="account-alert success">${esc(s.savePersonalMessage)}</div>` : ''}
        ${s.error ? `<div class="account-alert error">${esc(s.error)}</div>` : ''}
        <form class="personal-profile-form" onsubmit="event.preventDefault(); submitSavePersonal();">
            <div class="avatar-uploader">
                <div class="avatar-circle">
                    ${avatarSrc ? `<img src="${avatarSrc}" alt="Avatar" />` : avatar(p.fullName || config.displayName || 'BN')}
                </div>
                <label class="btn outline btn-sm btn-upload-avatar">
                    ✎ Thay ảnh
                    <input type="file" accept="image/jpeg,image/png" style="display:none;" onchange="onAvatarFileSelected(this)" />
                </label>
                <small class="text-muted">Dung lượng file tối đa 1 MB<br />Định dạng: JPEG, PNG</small>
            </div>
            <div class="personal-form-fields">
                <div class="field">
                    <label for="personal-name">Họ và tên *</label>
                    <input id="personal-name" name="fullName" value="${esc(p.fullName || '')}" required minlength="2" maxlength="100" />
                </div>
                <div class="field">
                    <label for="personal-dob">Ngày sinh *</label>
                    <input id="personal-dob" name="dateOfBirth" type="date" value="${esc(p.dateOfBirth || '')}" required />
                </div>
                <div class="field">
                    <label>Giới tính *</label>
                    <div class="gender-radio-group">
                        <label><input type="radio" name="personalGender" value="0" ${Number(p.gender) === 0 ? 'checked' : ''} /> Nam</label>
                        <label><input type="radio" name="personalGender" value="1" ${Number(p.gender) === 1 ? 'checked' : ''} /> Nữ</label>
                        <label><input type="radio" name="personalGender" value="2" ${Number(p.gender) === 2 ? 'checked' : ''} /> Khác</label>
                    </div>
                </div>
                <div class="field">
                    <label for="personal-phone">Số điện thoại *</label>
                    <input id="personal-phone" name="phoneNumber" type="tel" value="${esc(p.phoneNumber || '')}" pattern="(0[0-9]{9}|[+]84[0-9]{9})" required />
                </div>
                <div class="field">
                    <label for="personal-email">Email</label>
                    <input id="personal-email" name="email" type="email" value="${esc(p.email || s.accountEmail || '')}" placeholder="example@email.com" />
                </div>
                <div class="field">
                    <label for="personal-address">Địa chỉ</label>
                    <input id="personal-address" name="address" value="${esc(p.address || '')}" placeholder="Số nhà, đường, quận/huyện..." />
                </div>
                <div class="form-actions">
                    <button class="btn primary" type="submit" ${s.savingPersonal ? 'disabled' : ''}>
                        ${s.savingPersonal ? 'Đang lưu…' : 'Lưu thay đổi'}
                    </button>
                </div>
            </div>
        </form>
    `;
    return patientAccountShell('personal', formHtml);
}

function renderRelativesContent() {
    const s = patientProfilesState;
    const relatives = s.relatives || [];

    return `
        <div class="account-content-header has-action">
            <h2>Thông tin người thân</h2>
            <button class="btn primary btn-sm" type="button" onclick="openAddRelativeModal()">
                + Thêm
            </button>
        </div>
        ${s.error ? `<div class="account-alert error">${esc(s.error)}</div>` : ''}
        ${
            relatives.length === 0
                ? `<div class="empty-relatives">
                    <p class="text-muted">Chưa có thông tin người thân được liên kết.</p>
                    <button class="btn outline btn-sm" type="button" onclick="openAddRelativeModal()">
                        ${icon('users')} Thêm người thân đầu tiên
                    </button>
                </div>`
                : `<div class="relatives-grid">
                    ${relatives
                        .map(
                            (r) => `
                        <div class="relative-card">
                            <div class="relative-card-badge">${esc(r.relationshipLabel || 'Người thân')}</div>
                            <strong class="relative-card-name">${esc(r.fullName)}</strong>
                            <div class="relative-card-meta">
                                <span><strong>Ngày sinh:</strong> ${esc(r.dateOfBirth || '—')}</span>
                                <span><strong>Giới tính:</strong> ${Number(r.gender) === 1 ? 'Nữ' : Number(r.gender) === 2 ? 'Khác' : 'Nam'}</span>
                                <span><strong>Số điện thoại:</strong> ${esc(r.phoneNumber || '—')}</span>
                                ${r.medicalCode ? `<span><strong>Mã y tế:</strong> ${esc(r.medicalCode)}</span>` : ''}
                            </div>
                        </div>
                    `,
                        )
                        .join('')}
                </div>`
        }
    `;
}

function familyPage() {
    if (config.role !== 'PATIENT') {
        return `${heading('Hồ sơ người khám', 'Quản lý thông tin người khám và các liên kết được hệ thống xác nhận.', unavailableButton('Thêm người khám'))}
            ${unavailableNotice()}${pendingTable('Danh sách hồ sơ', ['Người khám', 'Ngày sinh', 'Quan hệ', 'Trạng thái liên kết'])}`;
    }
    return patientAccountShell('family', renderRelativesContent());
}

function onAvatarFileSelected(input) {
    if (!input.files || !input.files[0]) return;
    const file = input.files[0];
    if (file.size > 1024 * 1024) {
        alert('Dung lượng ảnh vượt quá 1 MB.');
        return;
    }
    const reader = new FileReader();
    reader.onload = (e) => {
        patientProfilesState.avatarPreview = e.target.result;
        render();
    };
    reader.readAsDataURL(file);
}

async function submitSavePersonal() {
    const s = patientProfilesState;
    const nameInput = document.getElementById('personal-name');
    const dobInput = document.getElementById('personal-dob');
    const phoneInput = document.getElementById('personal-phone');
    const emailInput = document.getElementById('personal-email');
    const addrInput = document.getElementById('personal-address');
    const genderChecked = document.querySelector('input[name="personalGender"]:checked');

    if (!nameInput || !dobInput || !phoneInput) return;

    s.savingPersonal = true;
    s.savePersonalMessage = '';
    s.error = '';
    render();

    try {
        const payload = {
            fullName: nameInput.value.trim(),
            dateOfBirth: dobInput.value,
            phoneNumber: phoneInput.value.trim(),
            gender: genderChecked ? Number(genderChecked.value) : 0,
            email: emailInput ? emailInput.value.trim() : null,
            address: addrInput ? addrInput.value.trim() : null,
        };

        const csrf = document.querySelector('[name="__RequestVerificationToken"]')?.value || '';
        const response = await fetch(config.savePersonalUrl || '/Patient/FamilyProfiles/SavePersonal', {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                RequestVerificationToken: csrf,
            },
            body: JSON.stringify(payload),
        });

        const body = await response.json();
        if (!response.ok) throw new Error(body.message || 'Không thể lưu thông tin.');

        s.selfProfile = {
            ...(s.selfProfile || {}),
            ...payload,
        };
        s.savePersonalMessage = 'Cập nhật thông tin cá nhân thành công.';
    } catch (err) {
        s.error = err.message;
    } finally {
        s.savingPersonal = false;
        render();
    }
}

function openAddRelativeModal() {
    openModal(
        'Thông tin người thân',
        `
        <form id="addRelativeForm" onsubmit="event.preventDefault(); submitAddRelative();">
            <div class="form-grid">
                <div class="field full">
                    <label for="rel-name">Họ và tên *</label>
                    <input id="rel-name" placeholder="Nhập họ và tên" required minlength="2" maxlength="100" />
                </div>
                <div class="field">
                    <label for="rel-gender">Giới tính *</label>
                    <select id="rel-gender" required>
                        <option value="0">Nam</option>
                        <option value="1">Nữ</option>
                        <option value="2">Khác</option>
                    </select>
                </div>
                <div class="field">
                    <label for="rel-relation">Mối quan hệ *</label>
                    <select id="rel-relation" required>
                        <option value="2">Con</option>
                        <option value="1">Vợ / Chồng</option>
                        <option value="3">Bố / Mẹ</option>
                        <option value="4">Anh / Chị / Em</option>
                        <option value="5">Khác</option>
                    </select>
                </div>
                <div class="field">
                    <label for="rel-dob">Ngày sinh *</label>
                    <input id="rel-dob" type="date" required />
                </div>
                <div class="field">
                    <label for="rel-phone">Số điện thoại *</label>
                    <input id="rel-phone" type="tel" placeholder="Nhập số điện thoại" pattern="(0[0-9]{9}|[+]84[0-9]{9})" required />
                </div>
                <div class="field full">
                    <label for="rel-email">Địa chỉ email</label>
                    <input id="rel-email" type="email" placeholder="Nhập địa chỉ email" />
                </div>
                <div class="field full">
                    <label for="rel-code">Mã y tế (nếu có)</label>
                    <input id="rel-code" placeholder="Nhập mã y tế" />
                </div>
            </div>
            <p class="text-muted small mt-2">
                Bằng việc nhấn vào nút <strong>+ Thêm</strong>, bạn đã đồng ý với <a href="#/public/guide" target="_blank">Chính sách bảo vệ dữ liệu cá nhân</a> của MediCare.
            </p>
            <div id="relativeModalError" class="account-alert error" style="display:none; margin-top:10px;"></div>
        </form>
        `,
        `
        <button class="btn outline" type="button" onclick="closeModal()">Huỷ</button>
        <button class="btn primary" type="button" onclick="submitAddRelative()">Thêm</button>
        `,
    );
}

let isSubmittingRelative = false;
async function submitAddRelative() {
    if (isSubmittingRelative) return;
    const nameEl = document.getElementById('rel-name');
    const genderEl = document.getElementById('rel-gender');
    const relationEl = document.getElementById('rel-relation');
    const dobEl = document.getElementById('rel-dob');
    const phoneEl = document.getElementById('rel-phone');
    const emailEl = document.getElementById('rel-email');
    const codeEl = document.getElementById('rel-code');
    const errEl = document.getElementById('relativeModalError');
    const submitBtn = document.querySelector('#modal [data-action="save"]') || document.querySelector('#modal .btn.primary');

    if (!nameEl || !dobEl || !phoneEl) return;
    if (!nameEl.value.trim() || !dobEl.value || !phoneEl.value.trim()) {
        if (errEl) {
            errEl.textContent = 'Vui lòng điền đủ các thông tin bắt buộc (*).';
            errEl.style.display = 'block';
        }
        return;
    }

    const payload = {
        fullName: nameEl.value.trim(),
        gender: Number(genderEl.value),
        relationship: Number(relationEl.value),
        dateOfBirth: dobEl.value,
        phoneNumber: phoneEl.value.trim(),
        email: emailEl?.value.trim() || null,
        medicalCode: codeEl?.value.trim() || null,
    };

    isSubmittingRelative = true;
    if (submitBtn) submitBtn.disabled = true;

    try {
        const csrf = document.querySelector('[name="__RequestVerificationToken"]')?.value || '';
        const response = await fetch(config.addRelativeUrl || '/Patient/FamilyProfiles/AddRelative', {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/json',
                RequestVerificationToken: csrf,
            },
            body: JSON.stringify(payload),
        });

        const body = await response.json();
        if (!response.ok) throw new Error(body.message || 'Không thể thêm người thân.');

        closeModal();
        patientProfilesState.loaded = false;
        ensurePatientProfiles();
    } catch (err) {
        if (errEl) {
            errEl.textContent = err.message;
            errEl.style.display = 'block';
        }
    } finally {
        isSubmittingRelative = false;
        if (submitBtn) submitBtn.disabled = false;
    }
}

const patientRecordsState = {
    status: 'idle', // idle | loading | ready | error
    profiles: [],
    items: [],
    inpatientAdmissions: [],
    selectedPatientId: '',
    selectedOutpatientId: null,
    selectedInpatientId: null,
    activeTab: 'outpatient',
    searchQuery: '',
    visibleOutpatientCount: 5,
    visibleInpatientCount: 5,
    error: '',
};

function setPatientRecordsTab(tab) {
    patientRecordsState.activeTab = tab;
    render();
}

function setPatientRecordsSearch(q) {
    patientRecordsState.searchQuery = q || '';
    patientRecordsState.visibleOutpatientCount = 5;
    patientRecordsState.visibleInpatientCount = 5;
    // Keep the original input, caret and IME composition alive while filtering.
    const results = document.getElementById('patient-record-results');
    if (!results) return;
    const template = document.createElement('template');
    template.innerHTML = recordsPage();
    for (const id of ['patient-record-tabs', 'patient-record-results']) {
        const current = document.getElementById(id);
        const next = template.content.getElementById(id);
        if (current && next) current.replaceWith(next);
    }
}

function showMorePatientRecords(kind) {
    if (kind === 'inpatient') patientRecordsState.visibleInpatientCount += 5;
    else patientRecordsState.visibleOutpatientCount += 5;
    render();
}

function ensurePatientRecords() {
    if (!config.authenticated || patientRecordsState.status !== 'idle') return;
    loadPatientRecords();
}

async function loadPatientRecords(patientId = patientRecordsState.selectedPatientId) {
    patientRecordsState.status = 'loading';
    patientRecordsState.error = '';
    patientRecordsState.selectedPatientId = patientId ? String(patientId) : '';
    render();
    try {
        const baseUrl = config.medicalRecordsUrl || '/Patient/MedicalRecords/List';
        const url = patientRecordsState.selectedPatientId
            ? `${baseUrl}?patientId=${encodeURIComponent(patientRecordsState.selectedPatientId)}`
            : baseUrl;
        const res = await fetch(url, {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json' },
        });
        const body = await res.json();
        if (!res.ok) throw new Error(body.message || 'Không tải được hồ sơ sức khỏe.');
        patientRecordsState.profiles = Array.isArray(body.profiles) ? body.profiles : [];
        patientRecordsState.items = Array.isArray(body.items) ? body.items : [];
        patientRecordsState.inpatientAdmissions = Array.isArray(body.inpatientAdmissions) ? body.inpatientAdmissions : [];
        patientRecordsState.status = 'ready';
    } catch (err) {
        patientRecordsState.status = 'error';
        patientRecordsState.error = err.message;
    }
    render();
}

function openMedicalRecordDetailModal(recordId) {
    patientRecordsState.selectedInpatientId = null;
    patientRecordsState.selectedOutpatientId = Number(recordId);
    render();
    window.scrollTo({ top: 0, behavior: 'smooth' });
}

function closeOutpatientDetailView() {
    patientRecordsState.selectedOutpatientId = null;
    render();
}

function ensureRecordDetailStyles() {
    if (document.getElementById('his-record-detail-styles')) return;
    const style = document.createElement('style');
    style.id = 'his-record-detail-styles';
    style.textContent = `
        .mc-rec-wrap { max-width: 1040px; margin: 0 auto; color: #0f172a; }
        .mc-rec-back-row { display: flex; justify-content: space-between; align-items: center; margin-bottom: 14px; gap: 10px; flex-wrap: wrap; }
        .mc-rec-header-card { background: #fff; border: 1px solid #d9e6ea; border-radius: 14px; padding: 20px 24px; margin-bottom: 14px; display: flex; justify-content: space-between; align-items: flex-start; gap: 16px; flex-wrap: wrap; }
        .mc-rec-title-row { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 8px; }
        .mc-rec-title { margin: 0; font-size: 23px; font-weight: 800; color: #0f172a; letter-spacing: -0.3px; }
        .mc-rec-sub { font-size: 13.5px; color: #475569; line-height: 1.65; }
        .mc-rec-actions { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; }
        .mc-btn-teal { background: #006d84; color: #fff; border: 1px solid #006d84; border-radius: 8px; padding: 9px 16px; font-size: 13.5px; font-weight: 600; cursor: pointer; text-decoration: none; display: inline-flex; align-items: center; gap: 6px; }
        .mc-btn-teal:hover { background: #00586b; }
        .mc-btn-outline { background: #fff; color: #006d84; border: 1px solid #b8d3da; border-radius: 8px; padding: 9px 16px; font-size: 13.5px; font-weight: 600; cursor: pointer; text-decoration: none; display: inline-flex; align-items: center; gap: 6px; }
        .mc-btn-outline:hover { background: #f0f8fa; }
        .mc-pill { display: inline-flex; align-items: center; gap: 4px; padding: 3px 10px; border-radius: 999px; font-size: 12px; font-weight: 600; }
        .mc-pill-green { background: #e8f5ee; color: #146c43; }
        .mc-pill-amber { background: #fef3c7; color: #92400e; }
        .mc-pill-red { background: #fee2e2; color: #991b1b; }
        .mc-alert-critical { background: #fef2f2; border: 1px solid #f5c2c7; border-radius: 10px; padding: 12px 16px; margin-bottom: 14px; color: #991b1b; font-size: 14px; font-weight: 600; }
        .mc-kpi-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; margin-bottom: 14px; }
        .mc-kpi-card { background: #fff; border: 1px solid #d9e6ea; border-radius: 12px; padding: 14px 16px; display: flex; flex-direction: column; gap: 4px; }
        .mc-kpi-label { font-size: 12.5px; color: #64748b; }
        .mc-kpi-val { font-size: 15.5px; font-weight: 700; color: #0f172a; line-height: 1.35; }
        .mc-kpi-link { font-size: 12.5px; font-weight: 600; color: #006d84; text-decoration: none; cursor: pointer; margin-top: 2px; background: none; border: none; padding: 0; text-align: left; }
        .mc-kpi-link:hover { text-decoration: underline; }
        .mc-allergy-line { font-size: 13.5px; color: #334155; margin: 2px 0 16px 2px; }
        .mc-allergy-warn { background: #fef2f2; border: 1px solid #dc2626; border-left: 4px solid #b91c1c; border-radius: 10px; padding: 11px 16px; margin-bottom: 16px; color: #7f1d1d; font-size: 13.5px; }
        .mc-acc { background: #fff; border: 1px solid #d9e6ea; border-radius: 12px; margin-bottom: 12px; overflow: hidden; }
        .mc-acc summary { list-style: none; padding: 16px 20px; display: flex; justify-content: space-between; align-items: center; gap: 12px; cursor: pointer; user-select: none; }
        .mc-acc summary::-webkit-details-marker { display: none; }
        .mc-acc-title { font-size: 15.5px; font-weight: 700; color: #0f172a; }
        .mc-acc-meta { display: inline-flex; align-items: center; gap: 10px; font-size: 13px; color: #475569; font-weight: 600; }
        .mc-acc-chev { font-size: 12px; color: #64748b; transition: transform 0.16s ease; display: inline-block; }
        .mc-acc[open] .mc-acc-chev { transform: rotate(180deg); }
        .mc-acc-body { padding: 0 20px 18px 20px; border-top: 1px solid #eef4f6; }
        .mc-med-row { display: grid; grid-template-columns: minmax(180px, 2.2fr) repeat(4, minmax(64px, 0.75fr)); gap: 10px; align-items: center; padding: 13px 0; border-bottom: 1px solid #eef4f6; }
        .mc-med-row:last-child { border-bottom: none; padding-bottom: 2px; }
        .mc-med-col { text-align: center; }
        .mc-med-col-lbl { font-size: 11.5px; color: #64748b; margin-bottom: 2px; }
        .mc-med-col-val { font-size: 13.5px; font-weight: 700; color: #0f172a; }
        .mc-vital-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; padding-top: 14px; }
        .mc-vital-card { border: 1px solid #d9e6ea; border-radius: 10px; padding: 12px 14px; background: #fff; }
        .mc-vital-card.abn { background: #fff5f5; border-color: #f5c2c7; }
        .mc-vital-name { font-size: 12px; color: #64748b; }
        .mc-vital-val { font-size: 16px; font-weight: 800; color: #0f172a; margin: 3px 0 2px; }
        .mc-vital-status { font-size: 12px; font-weight: 600; color: #475569; }
        .mc-vital-card.abn .mc-vital-status { color: #b91c1c; }
        .mc-emergency-box { background: #fff; border: 1px solid #f5c2c7; border-radius: 12px; padding: 14px 20px; margin-top: 14px; }
        .mc-emergency-title { font-size: 14.5px; font-weight: 700; color: #991b1b; margin-bottom: 4px; }
        .mc-emergency-text { font-size: 13.5px; color: #334155; margin: 0; }
        .mc-rec-footer { margin-top: 14px; padding: 4px 2px; font-size: 12.5px; color: #64748b; display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8px; }
        @media (max-width: 780px) {
            .mc-kpi-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
            .mc-vital-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
            .mc-med-row { grid-template-columns: 1fr 1fr; }
            .mc-med-row > div:first-child { grid-column: 1 / -1; }
        }
        @media print {
            .no-print { display: none !important; }
            .mc-acc { break-inside: avoid; }
            .mc-rec-wrap { max-width: 100%; }
        }
    `;
    document.head.appendChild(style);
}

function jumpToRecordSection(sectionId) {
    const el = document.getElementById(sectionId);
    if (!el) return;
    if (el.tagName === 'DETAILS') el.open = true;
    el.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

function printMedicalRecordDocument() {
    const record = document.querySelector('#app .mc-rec-wrap');
    if (!record) return;
    // The portal shell is hidden by the existing print stylesheet. Print only this record.
    const copy = record.cloneNode(true);
    copy.classList.add('patient-record-print');
    copy.querySelectorAll('.no-print').forEach(el => el.remove());
    copy.querySelectorAll('details').forEach(el => { el.open = true; });
    copy.querySelectorAll('[id]').forEach(el => el.removeAttribute('id'));
    document.body.appendChild(copy);
    try {
        window.print();
    } finally {
        copy.remove();
    }
}

function formatRelationshipSubtitle(relLabel) {
    const label = (relLabel || 'Bản thân').trim();
    const low = label.toLowerCase();
    if (low === 'bản thân' || low === 'self') return 'Hồ sơ của bạn';
    return `Bạn đang xem hộ ${label.toLowerCase()}`;
}

function renderAllergyStrip(allergies) {
    const clean = (allergies || '').trim();
    const hasAllergy = clean && !['không', 'khong', 'no', 'none', 'không có', 'chưa ghi nhận', '—', '-'].includes(clean.toLowerCase());
    if (hasAllergy) {
        return `<div role="alert" class="mc-allergy-warn"><strong>⚠ Dị ứng:</strong> ${esc(clean)} — Luôn thông báo cho bác sĩ/dược sĩ trước khi dùng thuốc mới.</div>`;
    }
    return `<div class="mc-allergy-line"><strong>Dị ứng:</strong> Không ghi nhận dị ứng thuốc hoặc thức ăn.</div>`;
}

function parseMedScheduleCols(m) {
    const text = `${m.dosage || ''} ${m.usageInstructions || ''}`.toLowerCase();
    const unit = (m.unit || 'viên').trim();
    let sang = '–', trua = '–', toi = '–';

    const doseMatch = text.match(/(\d+(?:[.,]\d+)?)\s*(viên|gói|ống|ml|giọt|nhát|chai|lọ)/i);
    const doseStr = doseMatch ? `${doseMatch[1]} ${doseMatch[2]}` : `1 ${unit}`;

    let matched = false;
    if (text.includes('sáng') || text.includes('sang')) { sang = doseStr; matched = true; }
    if (text.includes('trưa') || text.includes('trua')) { trua = doseStr; matched = true; }
    if (text.includes('chiều') || text.includes('chieu') || text.includes('tối') || text.includes('toi') || text.includes('đêm') || text.includes('ngủ')) { toi = doseStr; matched = true; }

    if (!matched) {
        if (text.includes('x 3') || text.includes('3 lần') || text.includes('3l')) { sang = doseStr; trua = doseStr; toi = doseStr; }
        else if (text.includes('x 2') || text.includes('2 lần') || text.includes('2l')) { sang = doseStr; toi = doseStr; }
        else { sang = doseStr; }
    }

    const subtitle = m.usageInstructions || m.dosage || [m.activeIngredient, m.strength].filter(Boolean).join(' · ') || 'Theo hướng dẫn bác sĩ';
    return { sang, trua, toi, days: m.durationDays != null ? String(m.durationDays) : '–', subtitle };
}

function evaluateOutpatientVitals(v) {
    if (!v) return { cards: [], abnormalCount: 0, criticalMessages: [] };
    const cards = [];
    const criticalMessages = [];

    if (v.spo2 != null) {
        let status = 'Bình thường', abn = false;
        if (v.spo2 < 90) { status = 'Rất thấp'; abn = true; criticalMessages.push(`SpO2 ${v.spo2}% là mức rất thấp. Nếu người bệnh đang khó thở hoặc tím tái, hãy gọi 115 ngay.`); }
        else if (v.spo2 < 95) { status = 'Thấp'; abn = true; }
        cards.push({ name: 'SpO2', val: `${v.spo2}%`, status, abn });
    }
    if (v.pulse != null) {
        let status = 'Bình thường', abn = false;
        if (v.pulse > 100) { status = 'Cao'; abn = true; if (v.pulse > 130) criticalMessages.push(`Mạch ${v.pulse} lần/phút ở mức rất cao. Cần theo dõi sát hoặc liên hệ cơ sở y tế.`); }
        else if (v.pulse < 60) { status = 'Thấp'; abn = true; }
        cards.push({ name: 'Mạch', val: `${v.pulse} lần/phút`, status, abn });
    }
    if (v.systolicBp != null && v.diastolicBp != null) {
        let status = 'Bình thường', abn = false;
        if (v.systolicBp >= 140 && v.diastolicBp >= 90) { status = 'Cao'; abn = true; }
        else if (v.systolicBp >= 140) { status = 'Tâm thu cao'; abn = true; }
        else if (v.diastolicBp >= 90) { status = 'Tâm trương cao'; abn = true; }
        else if (v.systolicBp < 90 || v.diastolicBp < 60) { status = 'Thấp'; abn = true; }
        if (v.systolicBp >= 180 || v.diastolicBp >= 120) criticalMessages.push(`Huyết áp ${v.systolicBp}/${v.diastolicBp} mmHg ở mức tăng huyết áp cấp cứu. Hãy đi khám ngay.`);
        cards.push({ name: 'Huyết áp', val: `${v.systolicBp}/${v.diastolicBp}`, status, abn });
    }
    if (v.respiratoryRate != null) {
        let status = 'Bình thường', abn = false;
        if (v.respiratoryRate > 20) { status = 'Cao'; abn = true; }
        else if (v.respiratoryRate < 12) { status = 'Thấp'; abn = true; }
        cards.push({ name: 'Nhịp thở', val: `${v.respiratoryRate} lần/phút`, status, abn });
    }
    if (v.temperature != null) {
        let status = 'Bình thường', abn = false;
        if (v.temperature >= 38.5) { status = 'Sốt cao'; abn = true; }
        else if (v.temperature >= 37.5) { status = 'Sốt nhẹ'; abn = true; }
        else if (v.temperature < 35.5) { status = 'Hạ thân nhiệt'; abn = true; }
        cards.push({ name: 'Nhiệt độ', val: `${v.temperature} °C`, status, abn });
    }
    if (v.weight != null) cards.push({ name: 'Cân nặng', val: `${v.weight} kg`, status: '', abn: false });
    if (v.height != null) cards.push({ name: 'Chiều cao', val: `${v.height} cm`, status: '', abn: false });

    return { cards, abnormalCount: cards.filter((c) => c.abn).length, criticalMessages };
}

function formatVndPortal(val) {
    const num = Number(val || 0);
    return `${num.toLocaleString('vi-VN')}đ`;
}

function renderOutpatientDetailView(rec) {
    ensureRecordDetailStyles();
    const formatDateOnly = (val) => (typeof formatPortalDate === 'function' ? formatPortalDate(val) : String(val || '—'));
    const formatDateTime = (val) => (typeof formatPortalDateTime === 'function' ? formatPortalDateTime(val) : String(val || '—'));

    const diagnosisTitle = [rec.primaryDiagnosisCode, rec.primaryDiagnosisDesc].filter(Boolean).join(' – ') || 'Chưa cập nhật';
    const prescriptions = Array.isArray(rec.prescriptions) ? rec.prescriptions : [];
    const allMeds = prescriptions.flatMap((p) => p.items || []);
    const maxDays = allMeds.reduce((mx, m) => Math.max(mx, Number(m.durationDays || 0)), 0);
    const labOrders = Array.isArray(rec.labOrders) ? rec.labOrders : [];
    const pendingLabs = labOrders.filter((o) => o.status !== 'Đã có kết quả').length;
    const billing = rec.billingSummary || null;
    const billingItems = billing && Array.isArray(billing.items) ? billing.items : [];
    const isPaid = billing && billing.paymentStatusLabel === 'Đã thanh toán';
    const remainingOutpatient = billing ? Math.max(0, Number(billing.patientPayable || 0) - Number(billing.totalPaid || 0)) : 0;

    const vitalEval = evaluateOutpatientVitals(rec.vitalSigns);
    const criticalHtml = vitalEval.criticalMessages.length
        ? `<div role="alert" class="mc-alert-critical">${vitalEval.criticalMessages.map((m) => `<div>${esc(m)}</div>`).join('')}</div>`
        : '';

    const statusPillHtml = pendingLabs > 0
        ? `<span class="mc-pill mc-pill-amber">Đang chờ kết quả</span>`
        : `<span class="mc-pill mc-pill-green">Đã hoàn tất</span>`;

    const kpiWorkVal = pendingLabs > 0
        ? `Thực hiện ${pendingLabs} chỉ định`
        : rec.followUpDate
            ? `Tái khám ${formatDateOnly(rec.followUpDate)}`
            : 'Theo dõi tại nhà';
    const kpiWorkLink = pendingLabs > 0
        ? `<button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-op-labs')">Xem chỉ định</button>`
        : `<button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-op-conclusion')">Xem lời dặn</button>`;

    const kpiCostVal = !billing
        ? 'Chưa có hóa đơn'
        : isPaid
            ? `Đã trả ${formatVndPortal(billing.totalPaid)}`
            : `Còn trả ${formatVndPortal(remainingOutpatient)}`;

    const medsHtml = allMeds.length
        ? allMeds
              .map((m) => {
                  const col = parseMedScheduleCols(m);
                  return `<div class="mc-med-row">
                      <div>
                          <div style="font-size:14px; font-weight:700; color:#0f172a;">${esc(m.medicationName)}</div>
                          <div style="font-size:12.5px; color:#64748b; margin-top:2px;">${esc(col.subtitle)}</div>
                      </div>
                      <div class="mc-med-col"><div class="mc-med-col-lbl">Sáng</div><div class="mc-med-col-val">${esc(col.sang)}</div></div>
                      <div class="mc-med-col"><div class="mc-med-col-lbl">Trưa</div><div class="mc-med-col-val">${esc(col.trua)}</div></div>
                      <div class="mc-med-col"><div class="mc-med-col-lbl">Tối</div><div class="mc-med-col-val">${esc(col.toi)}</div></div>
                      <div class="mc-med-col"><div class="mc-med-col-lbl">Số ngày</div><div class="mc-med-col-val">${esc(col.days)}</div></div>
                  </div>`;
              })
              .join('')
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Không có đơn thuốc về nhà trong lượt khám này.</p>';

    const rxNotes = prescriptions.map((p) => p.note).filter(Boolean).join(' · ');

    const vitalsGridHtml = vitalEval.cards.length
        ? `<div class="mc-vital-grid">
            ${vitalEval.cards
                .map(
                    (c) => `<div class="mc-vital-card ${c.abn ? 'abn' : ''}">
                    <div class="mc-vital-name">${esc(c.name)}</div>
                    <div class="mc-vital-val">${esc(c.val)}</div>
                    ${c.status ? `<div class="mc-vital-status">${esc(c.status)}</div>` : ''}
                </div>`,
                )
                .join('')}
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Chưa ghi nhận chỉ số sinh hiệu trong lượt khám này.</p>';

    const labsHtml = labOrders.length
        ? `<div style="display:flex; flex-direction:column; gap:10px; padding-top:14px;">
            ${labOrders
                .map((o) => {
                    const params = Array.isArray(o.resultItems) ? o.resultItems : [];
                    const paramTable = params.length
                        ? `<div class="table-wrap" style="margin-top:8px;">
                            <table style="font-size:13px;">
                                <thead><tr><th>Chỉ số</th><th>Kết quả</th><th>Đơn vị</th><th>Tham chiếu</th><th>Đánh giá</th></tr></thead>
                                <tbody>
                                    ${params
                                        .map(
                                            (pt) => `<tr>
                                        <td><strong>${esc(pt.parameterName)}</strong></td>
                                        <td><strong style="color:${pt.isAbnormal ? '#b91c1c' : '#0f172a'};">${esc(pt.value)}</strong></td>
                                        <td>${esc(pt.unit || '—')}</td>
                                        <td>${esc(pt.referenceRange || '—')}</td>
                                        <td>${pt.isAbnormal ? '<span class="mc-pill mc-pill-red">Bất thường</span>' : '<span class="mc-pill mc-pill-green">Bình thường</span>'}</td>
                                    </tr>`,
                                        )
                                        .join('')}
                                </tbody>
                            </table>
                        </div>`
                        : '';
                    return `<div style="border:1px solid #e2ecee; border-radius:10px; padding:12px 14px; background:#fbfdfe;">
                        <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:8px; margin-bottom:4px;">
                            <strong>${esc(o.serviceName)}</strong>
                            <span class="mc-pill ${o.status === 'Đã có kết quả' ? 'mc-pill-green' : 'mc-pill-amber'}">${esc(o.status)}</span>
                        </div>
                        <div style="font-size:13.5px; color:#334155;">${o.result ? esc(o.result) : '<span class="text-muted">Chưa có kết quả</span>'}</div>
                        ${paramTable}
                    </div>`;
                })
                .join('')}
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Không có chỉ định xét nghiệm hay chụp chiếu.</p>';

    const billingHtml = billing
        ? `<div style="padding-top:14px;">
            <div style="font-size:13px; color:#475569; margin-bottom:10px;">
                <strong>Số hóa đơn:</strong> ${esc(billing.invoiceNumber)}
                ${billing.paymentMethodLabel ? ` · <strong>Hình thức:</strong> ${esc(billing.paymentMethodLabel)}` : ''}
                ${billing.paidAt ? ` · <strong>Thanh toán lúc:</strong> ${esc(formatDateTime(billing.paidAt))}` : ''}
            </div>
            ${
                billingItems.length
                    ? `<div class="table-wrap" style="margin-bottom:12px;">
                        <table style="font-size:13.5px;">
                            <thead><tr><th style="width:160px;">Nhóm chi phí</th><th>Nội dung</th><th style="width:140px; text-align:right;">Thành tiền</th></tr></thead>
                            <tbody>
                                ${billingItems
                                    .map((bi) => `<tr><td><span class="badge">${esc(bi.category)}</span></td><td>${esc(bi.description)}</td><td style="text-align:right;"><strong>${esc(formatVndPortal(bi.amount))}</strong></td></tr>`)
                                    .join('')}
                            </tbody>
                        </table>
                    </div>`
                    : ''
            }
            <div style="display:grid; grid-template-columns:repeat(auto-fit, minmax(160px, 1fr)); gap:10px; background:#f8fbfc; border:1px solid #d9e6ea; border-radius:10px; padding:12px 14px;">
                <div><div style="font-size:12px; color:#64748b;">Tổng chi phí</div><div style="font-size:15px; font-weight:700;">${esc(formatVndPortal(billing.grossTotal))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">BHYT chi trả</div><div style="font-size:15px; font-weight:700; color:#146c43;">- ${esc(formatVndPortal(billing.insuranceCovered))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">Người bệnh trả</div><div style="font-size:15px; font-weight:700; color:#006d84;">${esc(formatVndPortal(billing.patientPayable))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">Đã thanh toán</div><div style="font-size:15px; font-weight:700; color:#146c43;">${esc(formatVndPortal(billing.totalPaid))}</div></div>
            </div>
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Chưa phát sinh hóa đơn cho lượt khám này.</p>';

    const patientCode = rec.patientCode || `BN-${String(rec.patientId).padStart(6, '0')}`;

    return `
        <div class="mc-rec-wrap">
            <div class="mc-rec-back-row no-print">
                <button type="button" class="mc-btn-outline" onclick="closeOutpatientDetailView()">← Quay lại danh sách hồ sơ</button>
            </div>

            <div class="mc-rec-header-card">
                <div>
                    <div class="mc-rec-title-row">
                        <h1 class="mc-rec-title">Khám ngoại trú · ${esc(formatDateOnly(rec.examDate))}</h1>
                        ${statusPillHtml}
                    </div>
                    <div class="mc-rec-sub">
                        <div>${esc(rec.patientName)} · ${esc(rec.patientGender || '—')} · Sinh ${esc(formatDateOnly(rec.patientDateOfBirth))} · ${esc(patientCode)} · ${esc(formatRelationshipSubtitle(rec.patientRelationshipLabel))}</div>
                        <div>${esc(rec.departmentName)}, phòng ${esc(rec.roomNumber)} · ${esc(rec.doctorName)}</div>
                    </div>
                </div>
                <div class="mc-rec-actions no-print">
                    <a class="mc-btn-outline" href="#public/booking" onclick="navigate('public/booking'); return false;">Đặt lịch tái khám</a>
                    <button type="button" class="mc-btn-teal" onclick="printMedicalRecordDocument()">Tải PDF</button>
                </div>
            </div>

            ${criticalHtml}

            <div class="mc-kpi-grid">
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">${pendingLabs > 0 ? 'Chẩn đoán (sơ bộ)' : 'Chẩn đoán'}</div>
                    <div class="mc-kpi-val">${esc(diagnosisTitle)}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-op-conclusion')">${rec.secondaryDiagnosis ? '+1 bệnh kèm theo' : 'Xem kết luận'}</button>
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">Thuốc về nhà</div>
                    <div class="mc-kpi-val">${allMeds.length > 0 ? `${allMeds.length} loại${maxDays > 0 ? ` · ${maxDays} ngày` : ''}` : 'Không kê đơn'}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-op-meds')">Xem lịch uống</button>
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">${pendingLabs > 0 ? 'Việc cần làm' : 'Tái khám'}</div>
                    <div class="mc-kpi-val">${esc(kpiWorkVal)}</div>
                    ${kpiWorkLink}
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">Chi phí</div>
                    <div class="mc-kpi-val" style="color:${isPaid ? '#146c43' : '#0f172a'};">${esc(kpiCostVal)}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-op-billing')">Xem hóa đơn</button>
                </div>
            </div>

            ${renderAllergyStrip(rec.patientAllergies)}

            <details id="sec-op-meds" class="mc-acc" open>
                <summary>
                    <span class="mc-acc-title">Thuốc về nhà</span>
                    <span class="mc-acc-meta"><span>${allMeds.length} loại</span><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body">
                    ${medsHtml}
                    ${rxNotes ? `<div style="margin-top:10px; font-size:13px; color:#475569;"><strong>Lời dặn dùng thuốc:</strong> ${esc(rxNotes)}</div>` : ''}
                </div>
            </details>

            <details id="sec-op-conclusion" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Kết luận của bác sĩ</span>
                    <span class="mc-acc-meta"><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body" style="padding-top:14px; font-size:14px; line-height:1.75;">
                    ${rec.visitReason ? `<div><strong>Lý do khám:</strong> ${esc(rec.visitReason)}</div>` : ''}
                    <div><strong>Triệu chứng:</strong> ${esc(rec.symptoms || 'Không ghi nhận')}</div>
                    <div><strong>Khám lâm sàng:</strong> ${esc(rec.clinicalExamination || 'Không ghi nhận')}</div>
                    <div><strong>Chẩn đoán chính:</strong> ${esc(diagnosisTitle)}</div>
                    ${rec.secondaryDiagnosis ? `<div><strong>Chẩn đoán kèm theo:</strong> ${esc(rec.secondaryDiagnosis)}</div>` : ''}
                    <div><strong>Lời dặn & kết luận:</strong> ${esc(rec.conclusion || 'Không có')}</div>
                    ${rec.followUpDate ? `<div><strong>Ngày tái khám:</strong> <strong style="color:#006d84;">${esc(formatDateOnly(rec.followUpDate))}</strong></div>` : ''}
                </div>
            </details>

            <details id="sec-op-vitals" class="mc-acc" ${vitalEval.cards.length ? 'open' : ''}>
                <summary>
                    <span class="mc-acc-title">Chỉ số lúc khám</span>
                    <span class="mc-acc-meta">
                        ${vitalEval.abnormalCount > 0 ? `<span style="color:#b91c1c;">${vitalEval.abnormalCount} chỉ số bất thường</span>` : '<span>Bình thường</span>'}
                        <span class="mc-acc-chev">▾</span>
                    </span>
                </summary>
                <div class="mc-acc-body">${vitalsGridHtml}</div>
            </details>

            <details id="sec-op-labs" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Xét nghiệm và chụp chiếu</span>
                    <span class="mc-acc-meta">
                        <span>${labOrders.length === 0 ? 'Không có' : pendingLabs > 0 ? `${pendingLabs} chờ thực hiện` : `${labOrders.length} đã có kết quả`}</span>
                        <span class="mc-acc-chev">▾</span>
                    </span>
                </summary>
                <div class="mc-acc-body">${labsHtml}</div>
            </details>

            <details id="sec-op-billing" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Hóa đơn</span>
                    <span class="mc-acc-meta">
                        <span style="color:${isPaid ? '#146c43' : '#92400e'};">${esc(billing ? billing.paymentStatusLabel : 'Chưa có')}</span>
                        <span class="mc-acc-chev">▾</span>
                    </span>
                </summary>
                <div class="mc-acc-body">${billingHtml}</div>
            </details>

            <div class="mc-emergency-box">
                <div class="mc-emergency-title">Khi nào cần cấp cứu (hướng dẫn chung)</div>
                <p class="mc-emergency-text">Gọi 115 nếu khó thở, đau ngực dữ dội, lơ mơ hoặc triệu chứng nặng lên nhanh.</p>
            </div>

            <div class="mc-rec-footer">
                <span>Mã hồ sơ ${esc(rec.appointmentCode)} · ${esc(rec.doctorName)} · Cập nhật ${esc(formatDateTime(rec.updatedAt || rec.examDate))} · ${pendingLabs > 0 ? 'Chưa chốt kết luận' : isPaid ? 'Đã chốt' : 'Bản tạm tính'}</span>
                <span>🔒 Lượt xem đã được ghi nhật ký bảo mật</span>
            </div>
        </div>
    `;
}

function openInpatientHistoryDetailModal(admissionId) {
    patientRecordsState.selectedOutpatientId = null;
    patientRecordsState.selectedInpatientId = Number(admissionId);
    render();
    window.scrollTo({ top: 0, behavior: 'smooth' });
}

function closeInpatientHistoryDetailView() {
    patientRecordsState.selectedInpatientId = null;
    render();
}

function renderInpatientDetailView(adm) {
    ensureRecordDetailStyles();
    const formatDateOnly = (val) => (typeof formatPortalDate === 'function' ? formatPortalDate(val) : String(val || '—'));
    const formatDateTime = (val) => (typeof formatPortalDateTime === 'function' ? formatPortalDateTime(val) : String(val || '—'));
    const formatTimeOnly = (val) => {
        if (!val) return '—';
        const d = new Date(val);
        if (Number.isNaN(d.getTime())) return formatDateTime(val);
        return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
    };
    const getDateKey = (val) => {
        if (!val) return 'unknown';
        const d = new Date(val);
        if (Number.isNaN(d.getTime())) return String(val).slice(0, 10);
        return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
    };

    const dailyRecords = Array.isArray(adm.dailyRecords) ? adm.dailyRecords : [];
    const vitalSigns = Array.isArray(adm.vitalSigns) ? adm.vitalSigns : [];
    const billing = adm.billingSummary || null;
    const chargeLines = billing && Array.isArray(billing.chargeLines) ? billing.chargeLines : [];
    const isSettled = billing && billing.paymentStatusLabel === 'Đã quyết toán';
    const medCharges = chargeLines.filter((c) => c.category === 'Thuốc nội trú');

    const sortedRecords = [...dailyRecords].sort((a, b) => new Date(a.examDateTime || 0) - new Date(b.examDateTime || 0));
    const groupedByDay = [];
    const dayMap = new Map();
    for (const r of sortedRecords) {
        const key = getDateKey(r.examDateTime);
        if (!dayMap.has(key)) {
            const g = { dateKey: key, dateLabel: formatDateOnly(r.examDateTime), items: [] };
            dayMap.set(key, g);
            groupedByDay.push(g);
        }
        dayMap.get(key).items.push(r);
    }

    const summaryRaw = (adm.dischargeSummary || '').trim();
    const formMatch = summaryRaw.match(/\[Hình thức:\s*([^\]]+)\]/i);
    const dischargeFormLabel = formMatch ? formMatch[1].trim() : 'Ra viện';
    const cleanDoctorNote = summaryRaw.replace(/\[Hình thức:\s*[^\]]+\]\s*/i, '').trim() || 'Theo dõi tại nhà theo hướng dẫn của bác sĩ.';

    const moneyKpiLabel = !billing
        ? 'Viện phí'
        : billing.balanceDue < 0
            ? 'Được hoàn lại'
            : billing.balanceDue > 0
                ? 'Còn phải trả'
                : 'Viện phí';
    const moneyKpiVal = !billing
        ? 'Chưa chốt'
        : billing.balanceDue < 0
            ? formatVndPortal(Math.abs(billing.balanceDue))
            : billing.balanceDue > 0
                ? formatVndPortal(billing.balanceDue)
                : 'Đã thanh toán đủ';
    const moneyKpiColor = !billing ? '#0f172a' : billing.balanceDue > 0 ? '#b91c1c' : '#146c43';

    const recordsHtml = groupedByDay.length
        ? `<div style="display:flex; flex-direction:column; gap:14px; padding-top:14px;">
            ${groupedByDay
                .map(
                    (dayGroup, dayIdx) => `
                <div style="border:1px solid #d9e6ea; border-radius:10px; overflow:hidden; background:#fff;">
                    <div style="background:#f3f9fb; padding:9px 14px; border-bottom:1px solid #d9e6ea; display:flex; justify-content:space-between; align-items:center;">
                        <strong style="font-size:14px; color:#006d84;">Ngày ${dayIdx + 1} · ${esc(dayGroup.dateLabel)}</strong>
                        <span class="mc-pill mc-pill-green">${dayGroup.items.length} lượt khám</span>
                    </div>
                    <div style="padding:12px 14px; display:flex; flex-direction:column; gap:10px;">
                        ${dayGroup.items
                            .map(
                                (r, vIdx) => `
                            <div style="border:1px solid #e4eef1; border-left:3px solid #006d84; border-radius:8px; padding:12px 14px; background:#fcfefe;">
                                <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:8px; margin-bottom:8px;">
                                    <div><span class="mc-pill mc-pill-green" style="margin-right:6px;">Lượt ${vIdx + 1}</span><strong>${esc(formatTimeOnly(r.examDateTime))}</strong></div>
                                    <span style="font-size:13px; color:#475569;">Bác sĩ khám: <strong>${esc(r.doctorName || '—')}</strong></span>
                                </div>
                                <div style="display:grid; grid-template-columns:repeat(auto-fit, minmax(210px, 1fr)); gap:8px 16px; font-size:13.5px;">
                                    <div><span style="color:#64748b; font-size:12px; display:block;">Chẩn đoán</span><strong>${esc(r.diagnosis || '—')}</strong></div>
                                    <div><span style="color:#64748b; font-size:12px; display:block;">Triệu chứng</span>${esc(r.symptoms || 'Không ghi nhận')}</div>
                                    <div><span style="color:#64748b; font-size:12px; display:block;">Khám lâm sàng</span>${esc(r.clinicalExamination || 'Không ghi nhận')}</div>
                                    <div><span style="color:#64748b; font-size:12px; display:block;">Diễn biến</span>${esc(r.progressNotes || '—')}</div>
                                </div>
                                <div style="margin-top:10px; padding:9px 12px; background:#f0f8fa; border-radius:8px; font-size:13.5px;">
                                    <strong style="color:#006d84;">Y lệnh / Thuốc & Điều trị:</strong> <span style="white-space:pre-line;">${esc(r.treatmentPlan || 'Không có y lệnh bổ sung')}</span>
                                </div>
                            </div>`,
                            )
                            .join('')}
                    </div>
                </div>`,
                )
                .join('')}
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Chưa có diễn biến lượt khám tại viện.</p>';

    const billingHtml = billing
        ? `<div style="padding-top:14px;">
            <div style="font-size:13px; color:#475569; margin-bottom:10px;">
                <strong>Số hóa đơn:</strong> ${esc(billing.invoiceNumber || 'Chưa chốt')} · <strong>Thời gian nằm viện:</strong> ${esc(billing.stayDays)} ngày · <strong>Tiền giường:</strong> ${esc(formatVndPortal(billing.bedTotal))}
            </div>
            <div class="table-wrap" style="margin-bottom:12px;">
                <table style="font-size:13.5px;">
                    <thead><tr><th style="width:140px;">Nhóm</th><th>Nội dung (Giường / Thuốc nội trú / Dịch vụ)</th><th style="width:70px; text-align:right;">SL</th><th style="width:120px; text-align:right;">Đơn giá</th><th style="width:130px; text-align:right;">Thành tiền</th></tr></thead>
                    <tbody>
                        ${chargeLines
                            .map((c) => `<tr><td><span class="badge">${esc(c.category)}</span></td><td>${esc(c.description)}</td><td style="text-align:right;">${c.category === 'Tiền giường' ? '—' : esc(c.quantity)}</td><td style="text-align:right;">${c.category === 'Tiền giường' ? '—' : esc(formatVndPortal(c.unitPrice))}</td><td style="text-align:right;"><strong>${esc(formatVndPortal(c.amount))}</strong></td></tr>`)
                            .join('')}
                    </tbody>
                </table>
            </div>
            <div style="display:grid; grid-template-columns:repeat(auto-fit, minmax(150px, 1fr)); gap:10px; background:#f8fbfc; border:1px solid #d9e6ea; border-radius:10px; padding:12px 14px;">
                <div><div style="font-size:12px; color:#64748b;">Tổng viện phí</div><div style="font-size:15px; font-weight:700;">${esc(formatVndPortal(billing.grossTotal))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">BHYT chi trả</div><div style="font-size:15px; font-weight:700; color:#146c43;">- ${esc(formatVndPortal(billing.insuranceCovered))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">Người bệnh trả</div><div style="font-size:15px; font-weight:700; color:#006d84;">${esc(formatVndPortal(billing.patientPayable))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">Đã tạm ứng</div><div style="font-size:15px; font-weight:700;">${esc(formatVndPortal(billing.totalDeposited))}</div></div>
                <div><div style="font-size:12px; color:#64748b;">${esc(moneyKpiLabel)}</div><div style="font-size:15px; font-weight:700; color:${moneyKpiColor};">${esc(moneyKpiVal)}</div></div>
            </div>
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Chưa có bảng kê viện phí.</p>';

    const medsInpatientHtml = medCharges.length
        ? `<div class="table-wrap" style="padding-top:12px;">
            <table style="font-size:13.5px;">
                <thead><tr><th>Thuốc / Y lệnh đã sử dụng</th><th style="width:90px; text-align:right;">SL</th><th style="width:140px; text-align:right;">Thành tiền</th></tr></thead>
                <tbody>
                    ${medCharges.map((m) => `<tr><td><strong>${esc(m.description)}</strong></td><td style="text-align:right;">${esc(m.quantity)}</td><td style="text-align:right;">${esc(formatVndPortal(m.amount))}</td></tr>`).join('')}
                </tbody>
            </table>
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Không có thuốc kê bổ sung riêng (xem y lệnh chi tiết trong mục Diễn biến tại viện).</p>';

    const vitalsTableHtml = vitalSigns.length
        ? `<div class="table-wrap" style="padding-top:12px;">
            <table style="font-size:13.5px;">
                <thead><tr><th>Thời gian đo</th><th>Người đo</th><th>Mạch</th><th>Huyết áp</th><th>Nhiệt độ</th><th>Nhịp thở</th><th>SpO2</th><th>Cân nặng</th><th>Ghi chú</th></tr></thead>
                <tbody>
                    ${vitalSigns
                        .map(
                            (v) => `<tr>
                        <td><strong>${esc(formatDateTime(v.recordedAt))}</strong></td>
                        <td>${esc(v.recordedBy || '—')}</td>
                        <td>${v.pulse != null ? `${esc(v.pulse)} l/p` : '—'}</td>
                        <td>${v.systolicBp != null && v.diastolicBp != null ? `${esc(v.systolicBp)}/${esc(v.diastolicBp)}` : '—'}</td>
                        <td>${v.temperature != null ? `${esc(v.temperature)} °C` : '—'}</td>
                        <td>${v.respiratoryRate != null ? `${esc(v.respiratoryRate)} l/p` : '—'}</td>
                        <td>${v.spo2 != null ? `${esc(v.spo2)}%` : '—'}</td>
                        <td>${v.weight != null ? `${esc(v.weight)} kg` : '—'}</td>
                        <td>${esc(v.notes || '—')}</td>
                    </tr>`,
                        )
                        .join('')}
                </tbody>
            </table>
        </div>`
        : '<p class="text-muted" style="font-size:13.5px; margin:12px 0 0;">Chưa có dữ liệu đo sinh hiệu theo dõi trong đợt điều trị này.</p>';

    const patientCode = adm.patientCode || `BN-${String(adm.patientId).padStart(6, '0')}`;

    return `
        <div class="mc-rec-wrap">
            <div class="mc-rec-back-row no-print">
                <button type="button" class="mc-btn-outline" onclick="closeInpatientHistoryDetailView()">← Quay lại danh sách hồ sơ</button>
            </div>

            <div class="mc-rec-header-card">
                <div>
                    <div class="mc-rec-title-row">
                        <h1 class="mc-rec-title">Nằm viện · ${esc(formatDateOnly(adm.admissionDate))}</h1>
                        <span class="mc-pill mc-pill-green">${esc(adm.statusLabel)}</span>
                        ${billing ? `<span class="mc-pill ${isSettled ? 'mc-pill-green' : 'mc-pill-amber'}">${esc(billing.paymentStatusLabel)}</span>` : ''}
                    </div>
                    <div class="mc-rec-sub">
                        <div>${esc(adm.patientName)} · ${esc(adm.patientGender || '—')} · Sinh ${esc(formatDateOnly(adm.patientDateOfBirth))} · ${esc(patientCode)} · ${esc(formatRelationshipSubtitle(adm.patientRelationshipLabel))}</div>
                        <div>${esc(adm.departmentName)}, ${esc(adm.roomBed || '—')} · ${esc(adm.attendingDoctorName || '—')} · Vào ${esc(formatTimeOnly(adm.admissionDate))}${adm.dischargeDate ? `, ra ${esc(formatTimeOnly(adm.dischargeDate))}` : ''}</div>
                    </div>
                </div>
                <div class="mc-rec-actions no-print">
                    <a class="mc-btn-outline" href="#public/booking" onclick="navigate('public/booking'); return false;">Đặt lịch tái khám</a>
                    <button type="button" class="mc-btn-teal" onclick="printMedicalRecordDocument()">Tải PDF</button>
                </div>
            </div>

            <div class="mc-kpi-grid">
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">Chẩn đoán ra viện</div>
                    <div class="mc-kpi-val">${esc(adm.dischargeDiagnosis || adm.initialDiagnosis || 'Chưa cập nhật')}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-ip-conclusion')">Xem kết luận</button>
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">Thuốc & Điều trị</div>
                    <div class="mc-kpi-val">${medCharges.length > 0 ? `${medCharges.length} loại thuốc` : `${dailyRecords.length} lượt khám`}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-ip-meds')">Xem chi tiết</button>
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">Tái khám</div>
                    <div class="mc-kpi-val">Theo lời dặn</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-ip-conclusion')">Xem lời dặn</button>
                </div>
                <div class="mc-kpi-card">
                    <div class="mc-kpi-label">${esc(moneyKpiLabel)}</div>
                    <div class="mc-kpi-val" style="color:${moneyKpiColor};">${esc(moneyKpiVal)}</div>
                    <button type="button" class="mc-kpi-link" onclick="jumpToRecordSection('sec-ip-billing')">Xem hóa đơn</button>
                </div>
            </div>

            ${renderAllergyStrip(adm.patientAllergies)}

            <details id="sec-ip-conclusion" class="mc-acc" open>
                <summary>
                    <span class="mc-acc-title">Kết luận và lời dặn ra viện</span>
                    <span class="mc-acc-meta"><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body" style="padding-top:14px; font-size:14px; line-height:1.8;">
                    <div><strong>Chẩn đoán vào viện:</strong> ${esc(adm.initialDiagnosis || 'Chưa cập nhật')}</div>
                    <div><strong>Chẩn đoán ra viện:</strong> ${esc(adm.dischargeDiagnosis || 'Chưa cập nhật')}</div>
                    <div><strong>Hình thức:</strong> ${esc(dischargeFormLabel)}</div>
                    <div><strong>Lời dặn:</strong> <span style="white-space:pre-line;">${esc(cleanDoctorNote)}</span></div>
                </div>
            </details>

            <details id="sec-ip-meds" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Thuốc & Y lệnh nội trú</span>
                    <span class="mc-acc-meta"><span>${medCharges.length} loại</span><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body">${medsInpatientHtml}</div>
            </details>

            <details id="sec-ip-billing" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Viện phí</span>
                    <span class="mc-acc-meta"><span style="color:${isSettled ? '#146c43' : '#92400e'};">${esc(billing ? billing.paymentStatusLabel : 'Chưa có')}</span><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body">${billingHtml}</div>
            </details>

            <details id="sec-ip-progress" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Diễn biến tại viện</span>
                    <span class="mc-acc-meta"><span>${groupedByDay.length} ngày · ${dailyRecords.length} lượt khám</span><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body">${recordsHtml}</div>
            </details>

            <details id="sec-ip-vitals" class="mc-acc">
                <summary>
                    <span class="mc-acc-title">Sinh hiệu theo dõi tại viện</span>
                    <span class="mc-acc-meta"><span>${vitalSigns.length} lần đo</span><span class="mc-acc-chev">▾</span></span>
                </summary>
                <div class="mc-acc-body">${vitalsTableHtml}</div>
            </details>

            <div class="mc-emergency-box">
                <div class="mc-emergency-title">Khi nào cần cấp cứu (hướng dẫn chung)</div>
                <p class="mc-emergency-text">Gọi 115 nếu khó thở, đau ngực dữ dội, lơ mơ hoặc triệu chứng nặng lên nhanh.</p>
            </div>

            <div class="mc-rec-footer">
                <span>Mã hồ sơ ${esc(adm.admissionCode)} · ${esc(adm.attendingDoctorName || '—')} · Cập nhật ${esc(formatDateTime(adm.updatedAt || adm.dischargeDate || adm.admissionDate))}</span>
                <span>🔒 Lượt xem đã được ghi nhật ký bảo mật</span>
            </div>
        </div>
    `;
}
function recordsPage() {
    ensurePatientRecords();
    const s = patientRecordsState;
    if (s.status === 'ready' && s.selectedOutpatientId != null) {
        const selectedRec = s.items.find((r) => Number(r.id) === Number(s.selectedOutpatientId));
        if (selectedRec) {
            return renderOutpatientDetailView(selectedRec);
        }
        s.selectedOutpatientId = null;
    }
    if (s.status === 'ready' && s.selectedInpatientId != null) {
        const selectedAdm = s.inpatientAdmissions.find((a) => Number(a.admissionId) === Number(s.selectedInpatientId));
        if (selectedAdm) {
            return renderInpatientDetailView(selectedAdm);
        }
        s.selectedInpatientId = null;
    }
    const formatDateTime = (val) => (typeof formatPortalDateTime === 'function' ? formatPortalDateTime(val) : String(val || '—'));

    const profileFilter =
        s.profiles.length > 1
            ? `<select aria-label="Lọc theo người khám" onchange="loadPatientRecords(this.value)" style="min-width:210px;">
                <option value="" ${!s.selectedPatientId ? 'selected' : ''}>Tất cả người khám (${s.profiles.length})</option>
                ${s.profiles
                    .map(
                        (p) =>
                            `<option value="${esc(p.patientId)}" ${s.selectedPatientId === String(p.patientId) ? 'selected' : ''}>${esc(p.fullName)} (${esc(p.relationshipLabel)})</option>`,
                    )
                    .join('')}
            </select>`
            : '';

    const headerActions = `<div style="display:flex; gap:8px; align-items:center; flex-wrap:wrap;">
        <input type="search" aria-label="Tìm theo ngày, chẩn đoán, khoa" placeholder="Tìm ngày, chẩn đoán, khoa..." value="${esc(s.searchQuery)}" oninput="setPatientRecordsSearch(this.value)" style="min-width:220px; padding:7px 11px; border:1px solid #cbd5e1; border-radius:8px; font-size:13.5px;" />
        ${profileFilter}
        <button type="button" class="btn outline" onclick="loadPatientRecords()">${icon('refresh')}Làm mới</button>
    </div>`;

    const kw = (s.searchQuery || '').trim().toLowerCase();
    const filteredOp = kw
        ? s.items.filter((r) =>
              `${formatDateTime(r.examDate)} ${r.appointmentCode} ${r.patientName} ${r.departmentName} ${r.doctorName} ${r.primaryDiagnosisCode || ''} ${r.primaryDiagnosisDesc || ''}`
                  .toLowerCase()
                  .includes(kw),
          )
        : s.items;
    const filteredIp = kw
        ? s.inpatientAdmissions.filter((a) =>
              `${formatDateTime(a.admissionDate)} ${a.admissionCode} ${a.patientName} ${a.departmentName} ${a.attendingDoctorName || ''} ${a.initialDiagnosis || ''} ${a.dischargeDiagnosis || ''}`
                  .toLowerCase()
                  .includes(kw),
          )
        : s.inpatientAdmissions;

    const opSlice = filteredOp.slice(0, s.visibleOutpatientCount);
    const ipSlice = filteredIp.slice(0, s.visibleInpatientCount);

    let content = '';
    if (s.status === 'loading') {
        content = `<section class="card"><p style="padding:20px;">Đang tải hồ sơ sức khỏe…</p></section>`;
    } else if (s.status === 'error') {
        content = `<div class="notice error" role="alert">${esc(s.error)} <button type="button" class="btn outline" onclick="loadPatientRecords()">Thử lại</button></div>`;
    } else if (!s.items.length && !s.inpatientAdmissions.length) {
        content = `<section class="card">
            <header class="card-header"><h2>Hồ sơ khám bệnh</h2>${headerActions}</header>
            ${empty('Chưa có hồ sơ khám bệnh nào', 'Kết quả khám, chẩn đoán và đơn thuốc sẽ tự động hiển thị tại đây sau khi bác sĩ hoàn tất khám bệnh.', link('Đặt lịch khám', 'public/booking', 'calendar', 'btn primary'))}
        </section>`;
    } else {
        const tabsBar = `<div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:10px; margin-bottom:14px;">
            <div id="patient-record-tabs" style="display:flex; gap:8px;">
                <button type="button" class="${s.activeTab === 'outpatient' ? 'btn primary' : 'btn outline'}" onclick="setPatientRecordsTab('outpatient')">Ngoại trú (${filteredOp.length})</button>
                <button type="button" class="${s.activeTab === 'inpatient' ? 'btn primary' : 'btn outline'}" onclick="setPatientRecordsTab('inpatient')">Nội trú (${filteredIp.length})</button>
            </div>
            ${headerActions}
        </div>`;

        if (s.activeTab === 'inpatient') {
            const ipRowsHtml = ipSlice.length
                ? `<div class="table-wrap"><table><thead><tr>
                    <th scope="col">Ngày / Đợt điều trị</th>
                    <th scope="col">Người bệnh</th>
                    <th scope="col">Khoa / Phòng giường</th>
                    <th scope="col">Bác sĩ phụ trách</th>
                    <th scope="col">Chẩn đoán & Trạng thái</th>
                    <th scope="col">Thao tác</th>
                </tr></thead><tbody>
                    ${ipSlice
                        .map((a) => {
                            const diag = a.dischargeDiagnosis || a.initialDiagnosis || 'Đang theo dõi';
                            const recordCount = (a.dailyRecords || []).length;
                            return `<tr>
                                <td>
                                    <strong>${esc(formatDateTime(a.admissionDate))}</strong><br />
                                    <small class="text-muted">${esc(a.admissionCode)}${a.dischargeDate ? ` · Ra: ${esc(formatDateTime(a.dischargeDate))}` : ''}</small>
                                </td>
                                <td>${esc(a.patientName)}</td>
                                <td>${esc(a.departmentName)}<br /><small class="text-muted">${esc(a.roomBed || '—')}</small></td>
                                <td>${esc(a.attendingDoctorName || '—')}</td>
                                <td>
                                    <div>${esc(diag)}</div>
                                    <div style="margin-top:4px; display:flex; gap:4px; flex-wrap:wrap;">
                                        <span class="badge">${esc(a.statusLabel)}</span>
                                        ${recordCount > 0 ? `<span class="badge ok">${recordCount} lượt khám</span>` : ''}
                                    </div>
                                </td>
                                <td>
                                    <button type="button" class="btn outline" onclick="openInpatientHistoryDetailModal(${a.admissionId})">${icon('eye')}Xem hồ sơ</button>
                                </td>
                            </tr>`;
                        })
                        .join('')}
                </tbody></table></div>
                ${
                    filteredIp.length > ipSlice.length
                        ? `<div style="padding:12px 20px; text-align:center; border-top:1px solid #eef4f6;">
                            <button type="button" class="btn outline" onclick="showMorePatientRecords('inpatient')">Xem thêm (${filteredIp.length - ipSlice.length} đợt còn lại)</button>
                        </div>`
                        : ''
                }`
                : `<p class="text-muted" style="padding:20px; margin:0;">${kw ? 'Không tìm thấy đợt điều trị nội trú phù hợp.' : 'Chưa có đợt điều trị nội trú đã ra viện.'}</p>`;

            content = `${tabsBar}<section id="patient-record-results" class="card">
                <header class="card-header"><h2>Danh sách đợt điều trị nội trú (${filteredIp.length})</h2></header>
                ${ipRowsHtml}
            </section>`;
        } else {
            const opRowsHtml = opSlice.length
                ? `<div class="table-wrap"><table><thead><tr>
                    <th scope="col">Ngày khám</th>
                    <th scope="col">Người khám</th>
                    <th scope="col">Chuyên khoa</th>
                    <th scope="col">Bác sĩ</th>
                    <th scope="col">Kết quả / Chẩn đoán</th>
                    <th scope="col">Thao tác</th>
                </tr></thead><tbody>
                    ${opSlice
                        .map((r) => {
                            const diag = [r.primaryDiagnosisCode, r.primaryDiagnosisDesc].filter(Boolean).join(' – ') || r.conclusion || 'Đã hoàn tất khám';
                            const rxCount = (r.prescriptions || []).reduce((acc, p) => acc + (p.items ? p.items.length : 0), 0);
                            const labCount = (r.labOrders || []).length;
                            const subTags = [
                                rxCount > 0 ? `<span class="badge ok">${rxCount} thuốc</span>` : '',
                                labCount > 0 ? `<span class="badge">${labCount} cận lâm sàng</span>` : '',
                            ]
                                .filter(Boolean)
                                .join(' ');
                            return `<tr>
                                <td>
                                    <strong>${esc(formatDateTime(r.examDate))}</strong><br />
                                    <small class="text-muted">${esc(r.appointmentCode)}</small>
                                </td>
                                <td>${esc(r.patientName)}</td>
                                <td>${esc(r.departmentName)}<br /><small class="text-muted">Phòng ${esc(r.roomNumber)}</small></td>
                                <td>${esc(r.doctorName)}</td>
                                <td>
                                    <div>${esc(diag)}</div>
                                    ${subTags ? `<div style="margin-top:4px; display:flex; gap:4px; flex-wrap:wrap;">${subTags}</div>` : ''}
                                </td>
                                <td>
                                    <button type="button" class="btn outline" onclick="openMedicalRecordDetailModal(${r.id})">${icon('eye')}Xem hồ sơ</button>
                                </td>
                            </tr>`;
                        })
                        .join('')}
                </tbody></table></div>
                ${
                    filteredOp.length > opSlice.length
                        ? `<div style="padding:12px 20px; text-align:center; border-top:1px solid #eef4f6;">
                            <button type="button" class="btn outline" onclick="showMorePatientRecords('outpatient')">Xem thêm (${filteredOp.length - opSlice.length} lượt còn lại)</button>
                        </div>`
                        : ''
                }`
                : `<p class="text-muted" style="padding:20px; margin:0;">${kw ? 'Không tìm thấy lượt khám ngoại trú phù hợp.' : 'Chưa có lượt khám ngoại trú đã hoàn tất.'}</p>`;

            content = `${tabsBar}<section id="patient-record-results" class="card">
                <header class="card-header"><h2>Danh sách lượt khám ngoại trú (${filteredOp.length})</h2></header>
                ${opRowsHtml}
            </section>`;
        }
    }
    return `${heading('Hồ sơ sức khỏe', 'Bệnh án ngoại trú, hồ sơ điều trị nội trú, kết quả khám và đơn thuốc trực tiếp từ bác sĩ.')}${content}`;
}
