const mvcEntries = {
    'patient/booking': '/Booking',
    'patient/appointments': '/Patient/MyAppointments',
    'patient/profile': '/Patient/FamilyProfiles?tab=personal',
    'patient/family': '/Patient/FamilyProfiles?tab=family',
    'patient/records': '/Patient/MedicalRecords',
    'patient/notifications': '/Patient/Notifications',
    'account/login': '/Account/Login',
    'account/register': '/Account/Register',
    'account/settings': '/Account/ChangePassword',
};

function routeUrl(route) {
    const publicHome = config.publicHome || config.pathBase + '/';
    if (route === 'public/booking' || route.startsWith('public/booking?'))
        return (
            (config.bookingUrl || config.pathBase + '/Booking') +
            (route.includes('?') ? '?' + route.split('?')[1] : '')
        );
    if (route === 'public/home') return publicHome;
    if (route.startsWith('public/')) return publicHome + '#/' + route;
    const [page, query = ''] = route.split('?', 2);
    const entry = mvcEntries[page];
    if (!entry) return publicHome;
    return config.pathBase + entry + (query ? (entry.includes('?') ? '&' : '?') + query : '');
}

function go(route) {
    if (
        route.startsWith('public/booking') ||
        !route.startsWith('public/') ||
        config.initialRoute !== 'public/home'
    ) {
        location.assign(routeUrl(route));
        return;
    }
    closeModal();
    const [page, query = ''] = route.split('?', 2);
    const filters = new URLSearchParams(query);
    const sameSpecialty = page.startsWith('public/specialty/') && ui.route === page;
    ui.route = page;
    ui.address = route;
    ui.query = filters.get('q') || '';
    ui.department = filters.get('department') || '';
    const requestedPage = Number(filters.get('page'));
    ui.doctorPage = Number.isSafeInteger(requestedPage) && requestedPage > 0 ? requestedPage : 1;
    ui.mobileMenu = false;
    location.hash = '#/' + route;
    render();
    const sectionTarget =
        page === 'public/home' && filters.has('page')
            ? document.querySelector('#home-doctors-title')
            : sameSpecialty ? document.querySelector('.specialty-sections') : null;
    if (sectionTarget) {
        sectionTarget.scrollIntoView({ block: 'start', behavior: 'instant' });
        const focusTarget = sameSpecialty ? document.querySelector('.specialty-article') : sectionTarget;
        focusTarget?.focus({ preventScroll: true });
    } else {
        window.scrollTo({ top: 0, left: 0, behavior: 'instant' });
        document.querySelector(page === 'public/home' ? '#portal-main' : 'main h1')?.focus({ preventScroll: true });
    }
    if (catalog.status === 'idle') loadCatalog();
}

async function loadCatalog() {
    catalog = { status: 'loading', doctors: [], departments: [] };
    render();
    try {
        const response = await fetch(config.catalogUrl, {
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { Accept: 'application/json' },
        });
        if (!response.ok) throw new Error('Catalog request failed');
        const data = await response.json();
        if (!Array.isArray(data.doctors) || !Array.isArray(data.departments)) {
            throw new Error('Invalid catalog response');
        }
        catalog = {
            status: 'ready',
            doctors: data.doctors,
            departments: data.departments,
        };
    } catch {
        catalog = { status: 'error', doctors: [], departments: [] };
    }
    render();
}
