import { useEffect, useState } from "react";
import DatePicker from "react-multi-date-picker";
import persian from "react-date-object/calendars/persian";
import persian_fa from "react-date-object/locales/persian_fa";

type Attendance = { tripType: "internal" | "external"; ministerPresent: boolean | null; representative: string };
export type Pole = { id: number; name: string; responsibleId: string; provinces: { province: string }[] };
export type Trip = Attendance & { id: number; title: string; province: string; startDate: string; endDate: string; description?: string; companions?: {nationalId:string|null;name:string}[] };
type Person = { nationalId: string; displayName: string; title?: string };
type Api = (input: RequestInfo | URL, init?: RequestInit) => Promise<Response>;
const defaultAttendance: Attendance = { tripType: "internal", ministerPresent: null, representative: "" };
const blankPole: Pole = { id: 0, name: "", responsibleId: "", provinces: [] };
const blankTrip: Trip = { id: 0, title: "", province: "", startDate: "", endDate: "", ...defaultAttendance };

function AttendanceFields<T extends Attendance>({ value, onChange }: { value: T; onChange: (value: T) => void }) {
  return <>
    <label>نوع سفر<select value={value.tripType} onChange={event => onChange({
      ...value, tripType: event.target.value === "external" ? "external" : "internal", ministerPresent: null, representative: "",
    })}>
      <option value="internal">سفرهای استانی</option><option value="external">سفرهای برون دستگاهی</option>
    </select></label>
    {value.tripType === "external" && <label>حضور وزیر<select required
      value={value.ministerPresent === null ? "" : String(value.ministerPresent)}
      onChange={event => onChange({ ...value, ministerPresent: event.target.value === "" ? null : event.target.value === "true", representative: "" })}>
      <option value="">انتخاب کنید</option><option value="true">وزیر حضور دارد</option><option value="false">وزیر حضور ندارد</option>
    </select></label>}
    {value.tripType === "external" && value.ministerPresent === false &&
      <label>نام نمایندهٔ وزیر<input required maxLength={300} value={value.representative}
        onChange={event => onChange({ ...value, representative: event.target.value })}/></label>}
  </>;
}

async function read<T>(api: Api, path: string, init?: RequestInit): Promise<T> {
  const response = await api(path, { cache: "no-store", ...init });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new Error(data?.error || "دریافت یا ذخیرهٔ اطلاعات انجام نشد.");
  return data as T;
}

function save<T>(api: Api, path: string, data: unknown) {
  return read<T>(api, path, { method: "PUT", headers: { "Content-Type": "application/json" }, body: JSON.stringify(data) });
}

export function ProvincialPoles({ api, provinces, users }: { api: Api; provinces: string[]; users: Person[] }) {
  const [poles, setPoles] = useState<Pole[]>([]);
  const [form, setForm] = useState<Pole>(blankPole);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [personQuery, setPersonQuery] = useState("");
  useEffect(() => {
    let active = true;
    read<Pole[]>(api, "/api/provincial-poles").then(data => { if (active) setPoles(data); })
      .catch(cause => { if (active) setError(cause.message); });
    return () => { active = false; };
  }, [api]);

  const unavailable = new Set(poles.filter(pole => pole.id !== form.id).flatMap(pole => pole.provinces.map(item => item.province)));
  const [search, setSearch] = useState<{ term: string; matches: Person[]; error: string } | null>(null);
  const term = personQuery.trim();
  useEffect(() => {
    if (term.length < 2) return;
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      read<Person[]>(api, `/api/users/search?q=${encodeURIComponent(term)}`, { signal: controller.signal })
        .then(matches => { if (!controller.signal.aborted) setSearch({ term, matches, error: "" }); })
        .catch(cause => { if (!controller.signal.aborted) setSearch({ term, matches: [], error: cause.message }); });
    }, 250);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [api, term]);
  const matches = search?.term === term ? search.matches : [];
  const selected = matches.find(user => user.nationalId === form.responsibleId)
    ?? users.find(user => user.nationalId === form.responsibleId);
  return <section className="panel provincial-poles">
    <h2>قطب‌بندی استانی</h2>
    {error && <p className="notice" role="alert">{error}</p>}
    <label>قطب<select value={form.id} onChange={event => {
      setForm(poles.find(pole => pole.id === Number(event.target.value)) ?? blankPole);
      setPersonQuery("");
      setSearch(null);
      setError("");
    }}><option value={0}>قطب جدید</option>{poles.map(pole => <option key={pole.id} value={pole.id}>{pole.name}</option>)}</select></label>
    <form onSubmit={async event => {
      event.preventDefault();
      setError(""); setBusy(true);
      try {
        const pole = await save<Pole>(api, `/api/provincial-poles/${form.id}`, { ...form, provinces: form.provinces.map(item => item.province) });
        setPoles(current => [...current.filter(item => item.id !== pole.id), pole].sort((a, b) => a.name.localeCompare(b.name, "fa")));
        setForm(pole);
      } catch (cause) { setError((cause as Error).message); }
      finally { setBusy(false); }
    }}>
      <fieldset disabled={busy} className="provincial-fields">
        <label>نام قطب<input required maxLength={200} value={form.name} onChange={event => setForm({ ...form, name: event.target.value })}/></label>
        <label>جستجوی مسئول<input value={personQuery} onChange={event => setPersonQuery(event.target.value)} placeholder="نام، سمت یا کد ملی"/></label>
        <div className="member-search-results">
          {form.responsibleId && <p>مسئول انتخاب‌شده: <b>{selected?.displayName ?? form.responsibleId}</b></p>}
          {term.length < 2 ? <small>برای جست‌وجو دست‌کم دو حرف یا رقم وارد کنید.</small>
            : search?.term !== term ? <small role="status">در حال جست‌وجو…</small>
            : search.error ? <small role="alert">{search.error}</small>
            : matches.length === 0 ? <small role="status">کاربری پیدا نشد.</small>
            : matches.map(user => <button type="button" key={user.nationalId}
                className={form.responsibleId === user.nationalId ? "selected" : ""}
                aria-pressed={form.responsibleId === user.nationalId}
                onClick={() => setForm(current => ({ ...current, responsibleId: user.nationalId }))}>
                <span>{user.displayName}{user.title ? ` – ${user.title}` : ""}</span><small>{user.nationalId}</small>
              </button>)}
        </div>
        <fieldset className="provincial-province-options">
          <legend>استان‌های قطب</legend>
          {provinces.map(province => <label key={province}>
            <input type="checkbox" disabled={unavailable.has(province)} checked={form.provinces.some(item => item.province === province)}
              onChange={event => setForm({ ...form, provinces: event.target.checked ? [...form.provinces, { province }] : form.provinces.filter(item => item.province !== province) })}/>
            {province}
          </label>)}
        </fieldset>
        <button type="submit" className="primary" disabled={!form.provinces.length || !form.responsibleId}>{busy ? "در حال ذخیره…" : "ذخیره قطب"}</button>
      </fieldset>
    </form>
  </section>;
}

export function ProvincialTrips({ api, admin, onCreate, renderItems, renderPrint, formatDate, today, focusedTripId }: {
  api: Api; admin: boolean; focusedTripId?: number | null; onCreate: (trip: Trip, draft: boolean) => void;
  renderItems: (tripId: number | null, title: string) => React.ReactNode;
  renderPrint: (trip: Trip) => React.ReactNode;
  formatDate: (date: string) => string; today: () => string;
}) {
  const [trips, setTrips] = useState<Trip[]>([]);
  const [poles, setPoles] = useState<Pole[]>([]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [tripQuery, setTripQuery] = useState("");
  const [editing, setEditing] = useState<Trip | null>(null);
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  useEffect(() => {
    let active = true;
    Promise.all([read<Trip[]>(api, "/api/provincial-trips"), admin ? read<Pole[]>(api, "/api/provincial-poles") : Promise.resolve([])])
      .then(([availableTrips, availablePoles]) => {
        if (!active) return;
        setTrips(availableTrips); setPoles(availablePoles); setSelectedId(availableTrips[0]?.id ?? null);
      }).catch(cause => { if (active) setError(cause.message); })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [api, admin]);

  useEffect(() => {
    if (focusedTripId !== undefined && !loading) setSelectedId(focusedTripId);
  }, [focusedTripId, loading]);

  const selected = trips.find(trip => trip.id === selectedId);
  const provincePoles = new Map(poles.flatMap(pole => pole.provinces.map(item => [item.province, pole] as const)));
  return <section className="panel provincial-trips">
    <div className="section-head"><h2>سفرهای استانی</h2>
      {admin && !editing && <button type="button" className="primary" onClick={() => { setError(""); setEditing(blankTrip); }}>تعریف سفر</button>}
    </div>
    {error && <p className="notice" role="alert">{error}</p>}
    {loading && <p role="status">در حال دریافت سفرها…</p>}
    {admin && <label>جستجوی سفر<input value={tripQuery} onChange={event=>setTripQuery(event.target.value)} placeholder="عنوان، استان یا توضیحات سفر"/></label>}
    <label>سفر<select value={selectedId ?? ""} onChange={event => { setSelectedId(Number(event.target.value) || null); setEditing(null); setError(""); }}>
      <option value="">سوابق سفرهای پیشین</option>
      {trips.filter(trip=>trip.id===selectedId || !tripQuery.trim() || `${trip.title} ${trip.province} ${trip.description??""} ${trip.startDate}`.toLocaleLowerCase("fa").includes(tripQuery.trim().toLocaleLowerCase("fa"))).map(trip => <option key={trip.id} value={trip.id}>{trip.title} · {trip.province} · {formatDate(trip.startDate)}</option>)}
    </select></label>
    {editing && <form onSubmit={async event => {
      event.preventDefault();
      setBusy(true); setError("");
      try {
        const trip = await save<Trip>(api, `/api/provincial-trips/${editing.id}`, {...editing,companionIds:(editing.companions??[]).filter(person=>person.nationalId).map(person=>person.nationalId),otherCompanions:(editing.companions??[]).filter(person=>!person.nationalId).map(person=>person.name)});
        setTrips(current => [...current.filter(item => item.id !== trip.id), trip].sort((a, b) => b.startDate.localeCompare(a.startDate) || b.id - a.id));
        setSelectedId(trip.id); setEditing(null);
      } catch (cause) { setError((cause as Error).message); }
      finally { setBusy(false); }
    }}>
      <fieldset disabled={busy} className="provincial-fields">
        <label>عنوان سفر<input required maxLength={300} value={editing.title} onChange={event => setEditing({ ...editing, title: event.target.value })}/></label>
        <label>استان<select required value={editing.province}
          onChange={event => setEditing({ ...editing, province: event.target.value })}><option value="">انتخاب استان</option>
          {Array.from(new Set([...provincePoles.keys(), ...(editing.province ? [editing.province] : [])])).sort((a,b) => a.localeCompare(b, "fa"))
            .map(province => <option key={province} value={province}>{province}{provincePoles.has(province) ? ` – ${provincePoles.get(province)!.name}` : ""}</option>)}
        </select></label>
        {!provincePoles.size && <p>برای تعریف سفر، ابتدا در بخش کاربران قطب‌بندی استانی را ثبت کنید.</p>}
        {(["startDate", "endDate"] as const).map(field => <label key={field}>{field === "startDate" ? "تاریخ شروع" : "تاریخ پایان"}
          <DatePicker calendar={persian} locale={persian_fa} format="YYYY/MM/DD"
            value={editing[field] ? new Date(editing[field] + "T12:00:00") : undefined}
            onChange={date => {
              const local = date?.toDate();
              const iso = local ? [local.getFullYear(), String(local.getMonth() + 1).padStart(2, "0"), String(local.getDate()).padStart(2, "0")].join("-") : "";
              setEditing({ ...editing, [field]: iso });
            }}/>
        </label>)}
        <AttendanceFields value={editing} onChange={setEditing}/><label>توضیحات سفر<textarea rows={4} maxLength={5000} value={editing.description??""} onChange={event=>setEditing({...editing,description:event.target.value})}/></label><TripCompanions api={api} value={editing.companions??[]} onChange={companions=>setEditing({...editing,companions})}/>
        <div className="provincial-actions">
          <button className="primary" disabled={!editing.startDate || !editing.endDate || editing.endDate < editing.startDate}>ذخیره سفر</button>
          <button className="secondary" type="button" onClick={() => setEditing(null)}>انصراف</button>
        </div>
      </fieldset>
    </form>}
    {selected && <div className="provincial-trip-summary">
      <h3>{selected.title}</h3>
      <p>{selected.province} · {formatDate(selected.startDate)} تا {formatDate(selected.endDate)} · {selected.tripType === "internal"
        ? "سفرهای استانی" : selected.ministerPresent ? "سفرهای برون دستگاهی، با حضور وزیر" : `سفرهای برون دستگاهی، نمایندهٔ وزیر ${selected.representative}`}</p>
      {selected.description&&<p style={{whiteSpace:"pre-wrap"}}>توضیحات سفر: {selected.description}</p>}{!!selected.companions?.length&&<p>همراهان وزیر: {selected.companions.map(person=>person.name).join("، ")}</p>}
      {admin && <div className="provincial-actions">
        <button className="primary" onClick={() => onCreate(selected, false)}>ثبت مصوبه سفر</button>
        {selected.endDate >= today() && <button className="secondary" onClick={() => onCreate(selected, true)}>ثبت پیش‌نویس مصوبه کمیته</button>}
        <button className="secondary" onClick={() => { setError(""); setEditing(selected); }}>ویرایش سفر</button>
        {renderPrint(selected)}
      </div>}
    </div>}
    {!loading && renderItems(selectedId, selected?.title ?? "")}
  </section>;
}


function TripCompanions({api,value,onChange}:{api:Api;value:{nationalId:string|null;name:string}[];onChange:(value:{nationalId:string|null;name:string}[])=>void}){
 const [q,setQ]=useState(''),[people,setPeople]=useState<Person[]>([]),[other,setOther]=useState(''),[error,setError]=useState('');
 useEffect(()=>{setPeople([]);if(q.trim().length<2)return;const controller=new AbortController();const timer=setTimeout(()=>read<Person[]>(api,'/api/users/search?q='+encodeURIComponent(q.trim()),{signal:controller.signal}).then(setPeople).catch(cause=>{if(!controller.signal.aborted)setError(cause.message);}),250);return()=>{clearTimeout(timer);controller.abort();};},[q,api]);
 return <section><h4>همراهان وزیر</h4><label>انتخاب از کاربران<input value={q} onChange={event=>{setQ(event.target.value);setError('');}} placeholder="نام، سمت یا کد ملی"/></label>{error&&<small role="alert">{error}</small>}{people.map(person=><button type="button" className="secondary" key={person.nationalId} disabled={value.some(item=>item.nationalId===person.nationalId)} onClick={()=>{onChange([...value,{nationalId:person.nationalId,name:person.displayName}]);setQ('');}}>{person.displayName} · {person.title}</button>)}<label>سایر همراهان<input maxLength={200} value={other} onChange={event=>setOther(event.target.value)} placeholder="نام همراه خارج از کاربران سامانه"/></label><button type="button" className="secondary" disabled={!other.trim()} onClick={()=>{if(!value.some(person=>!person.nationalId&&person.name===other.trim()))onChange([...value,{nationalId:null,name:other.trim()}]);setOther('');}}>افزودن همراه</button><div>{value.map((person,index)=><button type="button" className="secondary" key={person.nationalId??person.name} onClick={()=>onChange(value.filter((_,i)=>i!==index))}>{person.name} ×</button>)}</div></section>;
}
