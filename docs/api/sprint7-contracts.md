# Contractele API pentru Sprint 7

Contractul de lucru urmează Sprint 7 Final2 §4 și §4a. Starea backendului a fost verificată pe `sprint0/p4-pregatire` la `1f442fc`. Toate rutele de mai jos au prefixul `/api/v1`.

- **HTTP** indică un răspuns capturat din API-ul real, cu date sintetice și login Identity unde ruta îl cere.
- **Cod** indică o rută înregistrată, verificată în endpoint, handler și DTO.
- **Propus** indică o rută sau o extensie agreată pentru Sprint 7. Owner-ul confirmă forma și exemplele la PR. Ariana întreține matricea, iar producătorul anunță consumatorii înainte de orice schimbare de contract.

## Convenții comune

- **A** – acces public, **AUTH** – autentificat, **S** – Student, **R** – Recruiter, **ADM** – Admin. Ownership-ul derivă din identitatea autentificată. Pentru recrutare, asocierea se face prin `RecruiterId`. Pentru suport, `subjectId` identifică **AccountId** al contului Student.
- Identitatea folosește `Authorization: Bearer <opaque>`, emisă de ASP.NET Core Identity. Clientul folosește tokenul ca string opac și citește rolul din `/auth/me`. Câmpul `refreshToken` apare în răspunsul Identity. La expirare, clientul trimite utilizatorul la Sign in. Sprint 7 prevede fluxul fără rută publică de refresh.
- JSON folosește camelCase, GUID și timestamp-uri ISO 8601 UTC. `?` marchează câmpuri opționale sau nullable. Listele sunt array-uri JSON, inclusiv `[]` la rezultat gol. Un 204 are body gol.
- Contractul țintă folosește 400 pentru input invalid, 401 pentru autentificare absentă sau invalidă, 403 pentru rol sau ownership insuficient, 404 pentru resursă absentă, 409 pentru conflict și 503 pentru indisponibilitate. Clientul acceptă erorile legacy ca text sau string JSON și citește `detail` din ProblemDetails la 503. Challenge-ul de autentificare poate avea body gol.
- Succesul la creare poate furniza `Location`. Apply și CreateOffer trimit ruta resursei create. Register trimite `/api/v1/auth/me`. Rutele de audit și salvarea internă AI History rămân operații interne.

## Rute existente

Coloana de acces și rezultat descrie contractul țintă. Diferențele rămase în backend sunt indicate în aceeași linie și detaliate mai jos. Erorile de autentificare și autorizare urmează convenția comună, cu excepțiile legacy indicate.

### Auth, oferte și studenți

| Metodă și rută | Verificare | Acces și ownership țintă | Request → rezultat | Owner BE → consumator |
|---|---|---|---|---|
| POST `/auth/login` | HTTP | A | LoginRequest → 200 LoginResponse, 400 input lipsă, 401 credențiale invalide | Ariana auth comun / Carina handler → Roberta |
| POST `/auth/register-student` | HTTP | A | RegisterRequest → 201 RegisterResponse, 400 validare, 409 email duplicat. Urmează login separat | Carina → Roberta |
| GET `/auth/me` | HTTP la toate cele trei roluri | AUTH, propria identitate | 200 AuthMe | Ariana → Roberta |
| GET `/offers` | HTTP, `activeOnly` existent | A | 200 Offer[]. Filtrele și paginarea Sprint 7 sunt propuse | Roberta → Carina / Roberta |
| GET `/offers/{id}` | HTTP | A | 200 Offer, 404 | Roberta → Carina / Roberta |
| POST `/offers` | Cod | R valid, owner din identitate | CreateOffer → 201 Offer și `Location`, 400 | Roberta → Roberta |
| PUT `/offers/{id}` | Cod, diferență de statut pentru rol | R owner | UpdateOffer → 204, 400, 404, 409. Refetch după succes sau conflict | Roberta → Roberta |
| POST `/offers/{id}/close` | Cod, diferență de statut pentru rol | R owner | Body gol → 204, 404, 409 la concurență. Închiderea repetată are succes | Roberta → Roberta |
| DELETE `/offers/{id}` | Cod, guard și restricție propuse | R owner | 204 pentru ofertă fără candidaturi, 404, 409 dacă există candidaturi în orice status | Roberta → Roberta |
| GET `/students` | Cod, guard și paginare propuse | ADM | 200 Student[], paginare opțională | Carina → Carina |
| POST `/students` | Cod, guard propus | ADM | StudentWrite → 201 Student, 400, 409 email duplicat. Creează profilul legacy. Contul Student se creează prin Register | Carina → Postman |
| GET `/students/{id}` | Cod, guard propus | S owner sau ADM | 200 Student, 404 | Carina → Carina |
| PUT `/students/{id}` | Cod, guard și update Identity propuse | S owner sau ADM | StudentWrite → 204, 400, 404, 409 email duplicat. Update-ul atomic al emailului și rotirea stamp-ului sunt propuse | Carina → Carina |
| DELETE `/students/{id}` | Cod, guard și restricții propuse | ADM | 204 fără candidaturi sau suport activ, 404, 409 când ștergerea e blocată. Ștergerea legăturilor trebuie să fie atomică | Carina → Carina |

### Candidaturi și AI

| Metodă și rută | Verificare | Acces și ownership țintă | Request → rezultat | Owner BE → consumator |
|---|---|---|---|---|
| POST `/candidacies` | Cod | S, identitatea din token | Apply → 201 Candidacy și `Location`, 400, 404, 409 la duplicate, limită, închidere sau expirare. `studentId` omis sau egal cu identitatea este valid, diferit dă 403 | Ariana identitate / Carina Apply → Carina |
| GET `/candidacies/{id}` | Cod, guard propus | S owner sau R owner al ofertei | 200 Candidacy, 404 | Daria → Daria / Ariana |
| GET `/students/{studentId}/candidacies` | HTTP | S owner | 200 StudentCandidacy[], `applicationDate` descrescător și `id` crescător la egalitate, 404 | Daria → Carina / Daria |
| GET `/students/{studentId}/candidacies/summary` | HTTP | S owner | 200 StudentSummary pentru toate candidaturile studentului, 404 | Daria → Daria |
| POST `/candidacies/{id}/withdraw` | Cod | S owner | Body gol → 204, 404, 409 la status neeligibil. Retragerea din Shortlisted produce notificare atomic | Daria → Daria |
| GET `/offers/{offerId}/candidacies` | Cod, owner, filtru și paginare propuse | R owner al ofertei | 200 OfferCandidacy[], 400 filtru/paginare invalidă, 404 | Ariana → Ariana |
| POST `/candidacies/{id}/decision` | Cod | R owner al ofertei | DecisionRequest → 200 DecisionResponse, 400 acțiune invalidă, 404, 409 tranziție/concurență | Ariana → Ariana |
| POST `/offers/{offerId}/cv-feedback` | HTTP cu și fără opt-in, guard integral propus | S autentificat și fără opt-in | FeedbackRequest → 200 Feedback și trei headere AI, 400, 404, 503 | Ariana contract/header / Carina endpoint → Carina |
| POST `/candidacies/{id}/ai-review` | Cod | R owner al ofertei | AIReviewRequest → 200 AIReview și două headere AI, 400, 404, 503 | Ariana → Ariana |
| GET `/ai-history` | HTTP, câmpuri aditive propuse | S, propriile intrări | 200 History[] cu intrări neexpirate, 401/403 | Daria → Daria / Carina |
| DELETE `/ai-history` | Cod | S, propriile intrări | 204, ștergere de listă inclusiv pentru intrări expirate | Daria → Daria |
| GET `/recruiters/me/notifications` | Cod, câmpuri aditive propuse | R, notificările ofertelor proprii | 200 Notification[], inclusiv `[]` | Daria → Daria / Roberta |
| GET `/ai/insights/skill-gaps` | Cod | R valid sau ADM, cu guard propriu | `fromDate?`, `toDate?` → 200 Insights, 400 perioadă invalidă | Ariana → Ariana |

### Suport cu impersonare read-only

Toate rutele au politică Admin și guard de actor. Operațiile din sesiune aplică regulile proprii de acces, expirare și audit. Un Admin își păstrează identitatea proprie în sesiune. Scrierile obișnuite sunt blocate cât timp sesiunea este activă.

| Metodă și rută | Verificare | Acces și ownership țintă | Request → rezultat | Owner BE → consumator |
|---|---|---|---|---|
| POST `/support/impersonation/sessions` | Cod | ADM, subiect cont Student permis | SupportStart → 201 SupportSession și `Location`, 400, 404, 503 audit/persistență | Daria → Daria |
| GET `/support/impersonation/sessions/current` | Cod | ADM, sesiunea activă a actorului | 200 SupportStatus sau 404. Clientul reconciliază sesiunea la refresh | Daria → Daria |
| GET `/support/impersonation/sessions/{opaqueSessionId}` | Cod | ADM conform guard-ului de actor | 200 SupportStatus, 403/404 | Daria → Daria |
| GET `/support/impersonation/sessions/{opaqueSessionId}/student-profile` | Cod | ADM în sesiune activă autorizată | 200 SupportProfile read-only, 403/404, 503 audit | Daria → Daria |
| GET `/support/impersonation/sessions/{opaqueSessionId}/students/{studentId}/profile` | Cod | ADM în sesiune activă, Studentul subiect | 200 SupportProfile read-only, 403/404, 503 audit. Rută alternativă pentru Postman | Daria → Postman |
| GET `/support/impersonation/sessions/{opaqueSessionId}/student-candidacies` | Cod | ADM în sesiune activă autorizată | 200 SupportCandidacies read-only, 403/404, 503 audit | Daria → Daria |
| POST `/support/impersonation/sessions/{opaqueSessionId}/stop` | Cod | ADM, actor autorizat | Body gol → 200 SupportStatus, 403/404, 409 conflict, 503 audit/persistență. Stop repetat pe o sesiune Stopped este idempotent | Daria → Daria |
| POST `/support/impersonation/sessions/{opaqueSessionId}/revoke` | Cod | ADM conform guard-ului existent | Body opțional `{reason?}` → 200 SupportStatus, 400 validare, 403/404, 409 conflict, 503 audit/persistență | Daria → Postman |
| POST, PUT, PATCH, DELETE pe `/support/impersonation/sessions/{opaqueSessionId}/student-profile` și `/support/impersonation/sessions/{opaqueSessionId}/student-candidacies` | Cod, două mapări `MapMethods` | ADM și guard de sesiune | 403 pentru scriere în sesiunea read-only, cu audit. Se aplică erorile guard-ului și 503 la audit indisponibil | Daria → teste |

## Rute propuse pentru Sprint 7

| Metodă și rută | Acces și ownership | Request → rezultat agreat | Owner BE → consumator |
|---|---|---|---|
| GET `/recruiters/me/offers` | R valid, doar ofertele proprii | `page?`, `pageSize?` → 200 RecruiterOffer[], inclusiv `[]`, 400 invalid | Roberta → Roberta / Ariana |
| GET `/recruiters/me/offers/summary` | R valid, toate ofertele proprii | 200 RecruiterOfferSummary, independent de pagina curentă | Roberta → Roberta |
| GET `/support/impersonation/subjects` | ADM, conturi Student valide | `search?`, `page?`, `pageSize?` → 200 SupportSubject[], 400 invalid | Daria → Daria |

## Forme JSON

| Tip | Câmpuri și reguli |
|---|---|
| LoginRequest / LoginResponse | `{email,password}` → `{tokenType,accessToken,expiresIn,refreshToken}`. `tokenType` este `Bearer`, iar `expiresIn` exprimă durata în secunde |
| RegisterRequest / RegisterResponse | `{fullName,email,password}` → `{accountId,studentId,email,role}` cu rol Student |
| AuthMe | `{accountId,role,studentId?,recruiterId?,fullName?,email?}`. ID-urile de profil neaplicabile sunt omise în backendul curent. `fullName` vine din Student, cu `null` la Recruiter și Admin. `email` provine din Identity |
| Offer | `{id,title,companyName,requirements,deadline,maximumAvailableSlots,isClosed,version}`. Extensie Sprint 7 `description?` nullable |
| CreateOffer / UpdateOffer | `{title,companyName,requirements,deadline,maximumAvailableSlots}`, plus `version` la update. Extensie Sprint 7 `description?` nullable, maxim 4000 caractere. `id` și owner-ul sunt stabilite de API |
| RecruiterOffer | Propus, câmpurile Offer plus `acceptedCount,awaitingReviewCount,waitlistedCount,seatsLeft` ≥ 0. Awaiting = Submitted + Shortlisted. Seats left = max(0, capacity − accepted) |
| RecruiterOfferSummary | Propus, `{publishedCount,seatsAvailable,awaitingReviewCount}`. Published numără toate ofertele proprii. SeatsAvailable însumează locurile rămase la oferte deschise și neexpirate. Awaiting numără Submitted + Shortlisted pe toate ofertele proprii |
| Student / StudentWrite | `{id,fullName,email}` / `{fullName,email}` |
| Apply / Candidacy | `{offerId,studentId?}` → `{id,studentId,offerId,applicationDate,status}`. Trimite doar `offerId` pentru fluxurile noi |
| StudentCandidacy | `{id,offerId,offerTitle,companyName,applicationDate,status}` |
| StudentSummary | `{studentId,totalCount,activeCount,submittedCount,shortlistedCount,acceptedCount,rejectedCount,waitlistedCount,withdrawnCount}` |
| OfferCandidacy | `{id,studentId,studentFullName,applicationDate,status}` |
| DecisionRequest / DecisionResponse | `{action}` cu `Shortlist`, `Accept` sau `Reject` → `{id,status}`. Accept fără loc disponibil poate întoarce status `4` cu HTTP 200 |
| FeedbackRequest / Feedback | `{cvText,saveToHistory?}`, implicit false → `{matchedSkills,missingSkills,suggestions,summary}`. CV text obligatoriu, maxim 20.000 caractere |
| AIReviewRequest / AIReview | `{cvText}` obligatoriu, maxim 20.000 caractere → `{matchedSkills,missingOrUnclearSkills,evidence:[{skill,excerpt}],summary}` |
| History | `{id,offerId,provider,promptVersion,matchedSkills,missingSkills,evaluatedAtUtc,expiresAtUtc}`. Extensii Sprint 7 `offerTitle?,companyName?` nullable la ofertă ștearsă |
| Notification | `{id,candidacyId,offerId,studentId,kind,occurredAtUtc}`. Extensii Sprint 7 `offerTitle?,studentFullName?` nullable, în proiecția autorizată |
| SupportSubject | Propus, `{accountId,studentId,fullName,email}` |
| SupportStart | `{subjectId,reason,durationMinutes?}`, cu AccountId al subiectului și durată implicită conform configurării serverului |
| SupportSession / SupportStatus | `{sessionId,opaqueSessionId,actorId,subjectId,reason,createdAtUtc,expiresAtUtc,status,isReadOnly}`. Status include și `endedAtUtc?,revocationReason?` |
| SupportProfile | `{sessionId,actorId,subjectId,studentId,fullName,email,isReadOnlyImpersonation}` |
| SupportCandidacies | `{sessionId,actorId,subjectId,studentId,isReadOnlyImpersonation,candidacies:[{candidacyId,offerId,offerTitle,companyName,applicationDate,status}]}` |
| Insights | `{status,fromUtc,toUtc,previousFromUtc,previousToUtc,minimumCohortSize,eligibleEvaluations?,distinctContributors?,previousPeriodStatus?,suppressedSkillCount,skills:[{skill,missingCount,distinctContributors,frequency,smoothedRate,previousSmoothedRate?,rateChange?,trend}]}`. La InsufficientData, UI ascunde KPI și skill-urile sunt `[]` |

### Enum-uri și reguli de candidatură

| Câmp | Valori |
|---|---|
| Candidacy, StudentCandidacy, OfferCandidacy, SupportCandidacies și DecisionResponse `status` | `0` Submitted, `1` Shortlisted, `2` Accepted, `3` Rejected, `4` Waitlisted, `5` Withdrawn |
| Notification `kind` | `1` ShortlistedCandidacyWithdrawn |
| SupportSession și SupportStatus `status` | `0` Active, `1` Stopped, `2` Expired, `3` Revoked |
| Insights `status`, `previousPeriodStatus` | String-uri `Available`, `InsufficientData`. Statusul anterior poate fi null |
| Insights `trend` | String-uri `Rising`, `Falling`, `Stable`, `NotComparable` |

Active sunt Submitted, Shortlisted, Accepted și Waitlisted. Limita este de cinci active per student și o singură candidatură activă per pereche student/ofertă. Shortlist pornește din Submitted. Accept, Reject și Withdraw pornesc din Submitted sau Shortlisted. Waitlisted este un rezultat valid al deciziei Accept la capacitate epuizată. UI face refetch după decizie, fără scăderea optimistă a locurilor. Promovarea automată rămâne în afara Sprint 7. DTO-ul public Offer păstrează `maximumAvailableSlots` pentru compatibilitate. Ecranele Student omit indicatorii de capacitate.

## Filtre și paginare

- **Existent pe `GET /offers`.** `activeOnly` este `bool?`. Absent sau false returnează toate ofertele. True selectează ofertele cu `!isClosed` și `deadline > nowUtc`, independent de locuri. Verificarea HTTP a inclus o ofertă închisă și una expirată, adăugate în baza temporară după capturarea exemplelor.
- **Propus pentru oferte.** `search` caută în title, companyName, requirements și description. `skill` filtrează textul requirements. `company` cere egalitate case-insensitive. Textul este case-insensitive și se aplică trim. `status=open/closed/all` are prioritate față de `activeOnly`, iar o valoare necunoscută dă 400. Closed este complementul lui Open și include ofertele expirate. Fără status explicit se păstrează regula legacy. UI Student pornește cu Open și revine la Open după Clear.
- **Propus pentru candidaturile unei oferte.** `status` numeric opțional acceptă 0–5, totalul este calculat după filtrare, iar ordinea rămâne `applicationDate` descrescător, `id` crescător la egalitate. Selectorul Recruiter folosește lista ofertelor proprii.
- **Propus pentru SupportSubject.** `search` este opțional, iar lista conține numai Student cu cont valid. Detaliile potrivirii pentru căutare sunt confirmate de Daria la PR.
- **Existent pentru Insights.** `fromDate` și `toDate` au format `yyyy-MM-dd` și formează intervalul UTC `[fromDate,toDate)`. Implicit, `toDate` este azi UTC și perioada este de 30 zile. Maximul este configurabil, implicit 366 zile. O dată finală în viitor, o limită inversată sau o perioadă necomparabilă dă 400. Frontendul păstrează perioada editată la 400.

`PageRequest.Create(int? page, int? pageSize)` întoarce `Result<PageRequest>`. Implicit, valorile sunt 1 și 20. Sunt validate `page >= 1` și `1 <= pageSize <= 100`. `Skip` este calculat ca `int` din `(Page - 1) * PageSize`. Helperul curent acceptă o pagină foarte mare și poate produce overflow la citirea lui `Skip`. Fiecare endpoint care activează paginarea trebuie să respingă offset-ul care depășește `int.MaxValue` cu 400 înainte de aplicarea lui `Skip`.

`PagedResult<T>(Items, TotalCount, Page, PageSize).ToPagedOk(response)` trimite 200, array-ul `Items` și `X-Total-Count` cu `TotalCount` ca întreg zecimal invariant. Comportamentul helperului a fost verificat separat. Niciun endpoint curent nu apelează helperul. HTTP `GET /offers?page=2&pageSize=1` întoarce lista completă fără `X-Total-Count`.

Pentru endpointurile cu paginare agreată, se activează dacă apare cel puțin unul dintre `page` și `pageSize`. Fără ambele se păstrează lista completă. Se aplică filtrele și ordinea stabilă înainte de offset, iar totalul numără întregul rezultat filtrat, înainte de feliere. O pagină validă peste rezultat dă 200 cu `[]` și totalul real în header.

## Headere AI

| Header pe 200 | Valori | Rută |
|---|---|---|
| `X-InternHub-AI-Provider` | `Baseline`, `Ollama` | CV feedback și AI review |
| `X-InternHub-AI-Fallback` | `true`, `false` | CV feedback și AI review |
| `X-InternHub-AI-History` | `saved` după persistare, `not-requested` fără opt-in, `failed` cu feedback valid la eroare recuperabilă | CV feedback |

Anularea cerută de client se propagă. Indisponibilitatea providerului cu fallback dezactivat dă 503 ProblemDetails. Răspunsul public de istoric conține metadatele din tabelul History, cu `promptVersion` identificând versiunea. CV-ul brut, promptul, evidence și fingerprint-ul sunt excluse din răspuns.

## Diferențe de implementat și owner-i

| Owner | Comportament actual | Contract Sprint 7 |
|---|---|---|
| Roberta | Ofertele n-au `description`. GET listă aplică `activeOnly` și rămâne nepaginat | Adaugă `description`, filtrele, ordinea stabilă și paginarea, păstrând `activeOnly` și DTO-ul legacy |
| Roberta | PUT și close întorc 401 când identitatea recruiter nu se rezolvă, inclusiv la un rol autentificat nepotrivit. DELETE funcționează fără guard de owner și fără verificare candidaturi | Separă 401 de 403, gate de owner și conflict 409 pentru orice candidatură la DELETE |
| Roberta | PUT fără `version` pe o ofertă cu versiunea 0 a întors 204 în proba HTTP. DTO-ul curent permite bind la valoarea implicită 0 | Câmpul `version` este obligatoriu la update și trebuie validat explicit |
| Carina | CRUD Student legacy nu impune rol/ownership la rută. PUT actualizează profilul Student, fără sincronizare Identity. DELETE nu impune restricțiile de candidaturi și suport | Aplică guard-urile, update-ul atomic Identity cu stamp nou și ștergerea atomică restricționată. `POST /students` rămâne profil legacy, fără creare de cont |
| Carina | CV feedback permite cereri fără autentificare la opt-out. Guard-ul Student este invocat la opt-in | Student autentificat pentru ambele fluxuri, păstrând cele trei headere și DTO-ul |
| Ariana | Lista candidaturilor unei oferte nu impune owner și nu folosește filtru de status sau paginare | R owner, status 0–5 și paginare opțională cu total filtrat |
| Daria | GET candidacy by ID nu verifică rol sau ownership | Student owner sau Recruiter owner al ofertei |
| Daria | AI History nu include `offerTitle` și `companyName`, iar notificările nu includ `offerTitle` și `studentFullName` | Adaugă câmpurile nullable în proiecțiile autorizate, inclusiv la resurse lipsă |
| Roberta / Ariana / Carina / Daria | `PageRequest` validează intervalele, iar `Skip` nu protejează overflow. Rutele curente nu au paginare | Owner-ul fiecărei liste paginabile aplică validarea offset-ului, array-ul și `X-Total-Count`. Ariana deține contractul comun |

## Exemple capturate prin HTTP

Capturile provin din seed-ul demo pe SQLite temporar, cu Baseline și login Identity real. Datele sunt sintetice. Fișierele request pentru Auth arată forma payload-ului cu parola mascată, iar exemplul 200 de login păstrează durata raportată și maschează ambele tokenuri.

| Rută | Exemple |
|---|---|
| POST `/auth/login` | [request](examples/auth/login.request.json), [200](examples/auth/login.200.json) |
| POST `/auth/register-student` | [request](examples/auth/register-student.request.json), [201](examples/auth/register-student.201.json) |
| GET `/auth/me` | [Student](examples/auth/me.student.200.json), [Recruiter](examples/auth/me.recruiter.200.json), [Admin](examples/auth/me.admin.200.json) |
| GET `/offers`, GET `/offers/{id}` | [listă](examples/offers/list.200.json), [detalii](examples/offers/details.200.json) |
| GET `/students/{studentId}/candidacies`, GET `/students/{studentId}/candidacies/summary` | [listă](examples/candidacies/student-list.200.json), [sumar](examples/candidacies/student-summary.200.json) |
| POST `/offers/{offerId}/cv-feedback`, opt-out | [request](examples/cv-feedback/not-requested.request.json), [200](examples/cv-feedback/not-requested.200.json), [headere](examples/cv-feedback/not-requested.200.headers.json) |
| POST `/offers/{offerId}/cv-feedback`, opt-in | [request](examples/cv-feedback/saved.request.json), [200](examples/cv-feedback/saved.200.json), [headere](examples/cv-feedback/saved.200.headers.json) |
| GET `/ai-history` | [200 după opt-in](examples/ai-history/list.200.json) |
