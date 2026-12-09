import { useState, useEffect } from 'react';
import {
  api,
  type LoginResponse,
  type EstadoCuenta,
  type VolantePago,
  type ResultadoConciliacion,
  type AuditoriaItem,
} from './services/api';

interface Toast {
  id: number;
  tipo: 'ok' | 'error';
  mensaje: string;
}

export function App() {
  const [sesion, setSesion] = useState<LoginResponse | null>(() => {
    const token = localStorage.getItem('tributocore_token');
    const cuit = localStorage.getItem('tributocore_cuit');
    const rol = localStorage.getItem('tributocore_rol') as 'CONTRIBUYENTE' | 'INSPECTOR' | null;
    return token && cuit && rol ? { token, cuit, rol, expiraEnMinutos: 120 } : null;
  });

  const [toasts, setToasts] = useState<Toast[]>([]);
  const notificar = (mensaje: string, tipo: 'ok' | 'error' = 'ok') => {
    const id = Date.now();
    setToasts((prev) => [...prev, { id, tipo, mensaje }]);
    setTimeout(() => setToasts((prev) => prev.filter((t) => t.id !== id)), 4500);
  };

  // --- Estados de Login / Registro ---
  const [modoRegistro, setModoRegistro] = useState(false);
  const [cuitAuth, setCuitAuth] = useState('30712345678');
  const [claveAuth, setClaveAuth] = useState('Clave1234!');
  const [rolRegistro, setRolRegistro] = useState<'CONTRIBUYENTE' | 'INSPECTOR'>('CONTRIBUYENTE');
  const [cargandoAuth, setCargandoAuth] = useState(false);

  // --- Estados de Estado de Cuenta ---
  const [cuitConsulta, setCuitConsulta] = useState('');
  const [estadoCuenta, setEstadoCuenta] = useState<EstadoCuenta | null>(null);

  // --- Estados de Liquidación IIBB ---
  const [cuitLiq, setCuitLiq] = useState('');
  const [periodo, setPeriodo] = useState('2026-12');
  const [baseImponible, setBaseImponible] = useState('850000');
  const [vencimiento, setVencimiento] = useState('2026-12-20');

  // --- Estados de VEP y XML ---
  const [obligacionIdVep, setObligacionIdVep] = useState('');
  const [canalPagoVep, setCanalPagoVep] = useState('RED_LINK');
  const [vepGenerado, setVepGenerado] = useState<VolantePago | null>(null);
  const [xmlPreview, setXmlPreview] = useState<string | null>(null);

  // --- Estados Exclusivos de Inspector ---
  const [nuevoCuit, setNuevoCuit] = useState('');
  const [razonSocial, setRazonSocial] = useState('');
  const [condicionIva, setCondicionIva] = useState('RESPONSABLE_INSCRIPTO');
  const [alicuota, setAlicuota] = useState('3.5');
  const [tasaMora, setTasaMora] = useState('0.15');
  const [codigoLote, setCodigoLote] = useState('LOTE-20261202-01');
  const [archivoLote, setArchivoLote] = useState<File | null>(null);
  const [resultadoLote, setResultadoLote] = useState<ResultadoConciliacion | null>(null);
  const [auditoriaId, setAuditoriaId] = useState('1');
  const [auditorias, setAuditorias] = useState<AuditoriaItem[]>([]);

  useEffect(() => {
    if (sesion) {
      const cuitInicial = sesion.rol === 'CONTRIBUYENTE' ? sesion.cuit : '30712345678';
      setCuitConsulta(cuitInicial);
      setCuitLiq(cuitInicial);
      cargarEstadoCuenta(cuitInicial);
    }
  }, [sesion]);

  const cargarEstadoCuenta = async (cuit: string) => {
    if (!cuit.trim()) return;
    try {
      const data = await api.obtenerEstadoCuenta(cuit.trim());
      setEstadoCuenta(data);
    } catch (err: any) {
      setEstadoCuenta(null);
      notificar(err.message, 'error');
    }
  };

  const handleAuthSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setCargandoAuth(true);
    try {
      if (modoRegistro) {
        await api.registrarClaveFiscal(cuitAuth, claveAuth, rolRegistro);
        notificar('Clave Fiscal creada. Ahora iniciá sesión.');
        setModoRegistro(false);
      } else {
        const res = await api.login(cuitAuth, claveAuth);
        localStorage.setItem('tributocore_token', res.token);
        localStorage.setItem('tributocore_cuit', res.cuit);
        localStorage.setItem('tributocore_rol', res.rol);
        setSesion(res);
        notificar(`Bienvenido al Portal Fiscal (${res.rol})`);
      }
    } catch (err: any) {
      notificar(err.message, 'error');
    } finally {
      setCargandoAuth(false);
    }
  };

  const cerrarSesion = () => {
    localStorage.removeItem('tributocore_token');
    localStorage.removeItem('tributocore_cuit');
    localStorage.removeItem('tributocore_rol');
    setSesion(null);
    setEstadoCuenta(null);
    setVepGenerado(null);
    setXmlPreview(null);
    setResultadoLote(null);
    setAuditorias([]);
  };

  const handleLiquidar = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      const obligacion = await api.liquidarIIBB({
        cuit: cuitLiq,
        periodo,
        baseImponible: parseFloat(baseImponible),
        fechaVencimiento: `${vencimiento}T00:00:00Z`,
      });
      notificar(`DDJJ presentada. Obligación #${obligacion.id} generada por $${obligacion.capitalOriginal.toLocaleString('es-AR')}`);
      setObligacionIdVep(String(obligacion.id));
      cargarEstadoCuenta(cuitLiq);
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

 const handleGenerarVep = async (e: React.FormEvent) => {
  e.preventDefault();
  try {
    const vep = await api.generarVep(Number(obligacionIdVep), canalPagoVep);
    setVepGenerado(vep);
    setXmlPreview(null);
    notificar(`VEP ${vep.numeroVep} emitido para ${vep.canalPago}.`);
  } catch (err: any) {
    notificar(err.message, 'error');
  }
};

  const handleDescargarXml = async (numeroVep: string) => {
    try {
      const xml = await api.descargarVepXml(numeroVep);
      setXmlPreview(xml);
      const blob = new Blob([xml], { type: 'application/xml;charset=utf-8' });
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `${numeroVep}.xml`;
      link.click();
      URL.revokeObjectURL(url);
      notificar(`Archivo ${numeroVep}.xml descargado.`);
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

  const handleCrearContribuyente = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await api.crearContribuyente({
        cuit: nuevoCuit,
        razonSocial,
        condicionIva,
        alicuotaIIBB: parseFloat(alicuota),
      });
      notificar(`Contribuyente ${razonSocial} registrado.`);
      setCuitConsulta(nuevoCuit);
      cargarEstadoCuenta(nuevoCuit);
      setNuevoCuit('');
      setRazonSocial('');
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

  const handleProcesarMora = async () => {
    try {
      const res = await api.procesarMora(parseFloat(tasaMora));
      notificar(res.mensaje);
      if (cuitConsulta) cargarEstadoCuenta(cuitConsulta);
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

  const handleConciliarLote = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!archivoLote) return notificar('Seleccioná un archivo CSV o TXT primero.', 'error');
    try {
      const res = await api.conciliarLote(codigoLote, archivoLote);
      setResultadoLote(res);
      notificar(`Lote procesado: ${res.pagosImputados} pagos imputados.`);
      if (cuitConsulta) cargarEstadoCuenta(cuitConsulta);
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

  const handleConsultarAuditoria = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      const data = await api.obtenerAuditoria(Number(auditoriaId));
      setAuditorias(data);
      if (data.length === 0) notificar('Sin movimientos auditados para esa obligación.', 'error');
    } catch (err: any) {
      notificar(err.message, 'error');
    }
  };

  // ==================== VISTA DE LOGIN ====================
  if (!sesion) {
    return (
      <div className="min-h-screen bg-slate-900 flex items-center justify-center p-4">
        <div className="fixed top-4 right-4 z-50 space-y-2">
          {toasts.map((t) => (
            <div
              key={t.id}
              className={`px-4 py-3 rounded-lg shadow-lg text-sm font-medium text-white ${
                t.tipo === 'ok' ? 'bg-emerald-600' : 'bg-rose-600'
              }`}
            >
              {t.mensaje}
            </div>
          ))}
        </div>

        <div className="bg-white rounded-2xl shadow-2xl w-full max-w-md overflow-hidden">
          <div className="bg-sky-900 px-6 py-6 text-white">
            <span className="text-xs uppercase tracking-widest text-sky-300 font-semibold">
              Dirección General de Rentas
            </span>
            <h1 className="text-2xl font-bold mt-1">TributoCore</h1>
            <p className="text-sky-200 text-sm mt-1">Acceso con Clave Fiscal</p>
          </div>

          <form onSubmit={handleAuthSubmit} className="p-6 space-y-4">
            <div className="flex rounded-lg bg-slate-100 p-1 text-sm font-medium">
              <button
                type="button"
                onClick={() => setModoRegistro(false)}
                className={`flex-1 py-1.5 rounded-md transition ${
                  !modoRegistro ? 'bg-white text-sky-900 shadow-sm' : 'text-slate-600'
                }`}
              >
                Ingresar
              </button>
              <button
                type="button"
                onClick={() => setModoRegistro(true)}
                className={`flex-1 py-1.5 rounded-md transition ${
                  modoRegistro ? 'bg-white text-sky-900 shadow-sm' : 'text-slate-600'
                }`}
              >
                Generar Clave Fiscal
              </button>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 uppercase mb-1">
                CUIT / CUIL (sin guiones)
              </label>
              <input
                type="text"
                required
                value={cuitAuth}
                onChange={(e) => setCuitAuth(e.target.value)}
                className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-sky-600"
                placeholder="30712345678"
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 uppercase mb-1">
                Clave Fiscal
              </label>
              <input
                type="password"
                required
                value={claveAuth}
                onChange={(e) => setClaveAuth(e.target.value)}
                className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-sky-600"
              />
            </div>

            {modoRegistro && (
              <div>
                <label className="block text-xs font-semibold text-slate-600 uppercase mb-1">
                  Perfil de Acceso
                </label>
                <select
                  value={rolRegistro}
                  onChange={(e) => setRolRegistro(e.target.value as any)}
                  className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm bg-white"
                >
                  <option value="CONTRIBUYENTE">CONTRIBUYENTE</option>
                  <option value="INSPECTOR">INSPECTOR (Administrador Rentas)</option>
                </select>
              </div>
            )}

            <button
              type="submit"
              disabled={cargandoAuth}
              className="w-full bg-sky-800 hover:bg-sky-700 text-white font-semibold py-2.5 rounded-lg transition cursor-pointer"
            >
              {cargandoAuth ? 'Procesando...' : modoRegistro ? 'Registrar Clave Fiscal' : 'Ingresar al Portal'}
            </button>

            {!modoRegistro && (
              <div className="pt-2 border-t border-slate-100">
                <p className="text-xs text-slate-500 mb-2">Accesos rápidos de prueba:</p>
                <div className="grid grid-cols-2 gap-2 text-xs">
                  <button
                    type="button"
                    onClick={() => {
                      setCuitAuth('30712345678');
                      setClaveAuth('Clave1234!');
                    }}
                    className="bg-slate-100 hover:bg-slate-200 text-slate-700 py-1.5 px-2 rounded font-medium"
                  >
                    Contribuyente Demo
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setCuitAuth('20999999991');
                      setClaveAuth('Admin1234!');
                    }}
                    className="bg-slate-100 hover:bg-slate-200 text-slate-700 py-1.5 px-2 rounded font-medium"
                  >
                    Inspector Demo
                  </button>
                </div>
              </div>
            )}
          </form>
        </div>
      </div>
    );
  }

  // ==================== DASHBOARD PRINCIPAL ====================
  const esInspector = sesion.rol === 'INSPECTOR';

  return (
    <div className="min-h-screen bg-slate-100 text-slate-800">
      {/* Notificaciones Toast */}
      <div className="fixed top-4 right-4 z-50 space-y-2 max-w-sm">
        {toasts.map((t) => (
          <div
            key={t.id}
            className={`px-4 py-3 rounded-lg shadow-lg text-sm font-medium text-white ${
              t.tipo === 'ok' ? 'bg-emerald-600' : 'bg-rose-600'
            }`}
          >
            {t.mensaje}
          </div>
        ))}
      </div>

      {/* Navbar */}
      <header className="bg-sky-950 text-white shadow">
        <div className="max-w-6xl mx-auto px-4 py-4 flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-xl font-bold tracking-tight">TributoCore · Sistema de Recaudación</h1>
            <p className="text-xs text-sky-300">
              CUIT: <span className="font-mono font-semibold">{sesion.cuit}</span> · Rol:{' '}
              <span className="px-2 py-0.5 rounded bg-sky-800 text-sky-100 font-semibold">{sesion.rol}</span>
            </p>
          </div>
          <button
            onClick={cerrarSesion}
            className="bg-rose-600 hover:bg-rose-500 text-white text-sm font-medium px-4 py-2 rounded-lg transition cursor-pointer"
          >
            Cerrar Sesión
          </button>
        </div>
      </header>

      <main className="max-w-6xl mx-auto px-4 py-6 space-y-6">
        {/* SECCIÓN 1: ESTADO DE CUENTA CONSOLIDADO (VISTA SQL) */}
        <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6">
          <div className="flex flex-wrap items-center justify-between gap-4 mb-4">
            <div>
              <h2 className="text-lg font-bold text-slate-800">Estado de Cuenta Tributario</h2>
              <p className="text-xs text-slate-500">Consulta consolidada desde vista SQL vw_estado_cuenta</p>
            </div>
            {esInspector && (
              <div className="flex gap-2">
                <input
                  type="text"
                  value={cuitConsulta}
                  onChange={(e) => setCuitConsulta(e.target.value)}
                  placeholder="Buscar CUIT..."
                  className="border border-slate-300 rounded-lg px-3 py-1.5 text-sm"
                />
                <button
                  onClick={() => cargarEstadoCuenta(cuitConsulta)}
                  className="bg-sky-800 text-white text-sm px-4 py-1.5 rounded-lg hover:bg-sky-700"
                >
                  Consultar
                </button>
              </div>
            )}
          </div>

          {estadoCuenta ? (
            <div>
              <p className="text-sm font-semibold text-slate-700 mb-3">
                Razón Social: <span className="text-sky-900">{estadoCuenta.razonSocial}</span> (CUIT:{' '}
                {estadoCuenta.cuit})
              </p>
              <div className="grid grid-cols-1 sm:grid-cols-4 gap-4">
                <div className="bg-slate-50 p-4 rounded-lg border border-slate-200">
                  <p className="text-xs text-slate-500 uppercase font-semibold">Obligaciones Pendientes</p>
                  <p className="text-2xl font-bold text-slate-800 mt-1">{estadoCuenta.obligacionesPendientes}</p>
                </div>
                <div className="bg-slate-50 p-4 rounded-lg border border-slate-200">
                  <p className="text-xs text-slate-500 uppercase font-semibold">Capital Adeudado</p>
                  <p className="text-2xl font-bold text-slate-800 mt-1">
                    ${estadoCuenta.capitalAdeudado.toLocaleString('es-AR', { minimumFractionDigits: 2 })}
                  </p>
                </div>
                <div className="bg-amber-50 p-4 rounded-lg border border-amber-200">
                  <p className="text-xs text-amber-700 uppercase font-semibold">Intereses Resarcitorios</p>
                  <p className="text-2xl font-bold text-amber-800 mt-1">
                    ${estadoCuenta.interesesAdeudados.toLocaleString('es-AR', { minimumFractionDigits: 2 })}
                  </p>
                </div>
                <div className="bg-sky-50 p-4 rounded-lg border border-sky-200">
                  <p className="text-xs text-sky-800 uppercase font-semibold">Deuda Total Exigible</p>
                  <p className="text-2xl font-bold text-sky-950 mt-1">
                    ${estadoCuenta.deudaTotal.toLocaleString('es-AR', { minimumFractionDigits: 2 })}
                  </p>
                </div>
              </div>
            </div>
          ) : (
            <p className="text-sm text-slate-500">
              No se encontró información tributaria para el CUIT seleccionado.
            </p>
          )}
        </section>

        {/* SECCIÓN 2: LIQUIDACIÓN IIBB + GENERACIÓN DE VEP XML */}
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
          {/* Liquidar DDJJ IIBB */}
          <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6">
            <h2 className="text-lg font-bold text-slate-800 mb-1">Presentar DDJJ · Ingresos Brutos</h2>
            <p className="text-xs text-slate-500 mb-4">Cálculo automático según alícuota fiscal del contribuyente</p>

            <form onSubmit={handleLiquidar} className="space-y-3">
              <div>
                <label className="block text-xs font-semibold text-slate-600 mb-1">CUIT Contribuyente</label>
                <input
                  type="text"
                  required
                  disabled={!esInspector}
                  value={cuitLiq}
                  onChange={(e) => setCuitLiq(e.target.value)}
                  className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm disabled:bg-slate-100"
                />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-semibold text-slate-600 mb-1">Período Fiscal</label>
                  <input
                    type="text"
                    required
                    value={periodo}
                    onChange={(e) => setPeriodo(e.target.value)}
                    placeholder="2026-12"
                    className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-600 mb-1">Vencimiento</label>
                  <input
                    type="date"
                    required
                    value={vencimiento}
                    onChange={(e) => setVencimiento(e.target.value)}
                    className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
                  />
                </div>
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-600 mb-1">Base Imponible ($)</label>
                <input
                  type="number"
                  step="0.01"
                  required
                  value={baseImponible}
                  onChange={(e) => setBaseImponible(e.target.value)}
                  className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
                />
              </div>
              <button
                type="submit"
                className="w-full bg-sky-800 hover:bg-sky-700 text-white font-semibold py-2 rounded-lg text-sm transition cursor-pointer"
              >
                Liquidar Declaración Jurada
              </button>
            </form>
          </section>

          {/* Generar VEP y Descargar XML */}
     <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6">
       <h2 className="text-lg font-bold text-slate-800 mb-1">Volante Electrónico de Pago (VEP)</h2>
       <p className="text-xs text-slate-500 mb-4">Selección de red de cobro y exportación XML estándar</p>

       <form onSubmit={handleGenerarVep} className="space-y-3 mb-4">
         <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
           <div>
             <label className="block text-xs font-semibold text-slate-600 mb-1">ID de Obligación</label>
             <input
               type="number"
               required
               value={obligacionIdVep}
               onChange={(e) => setObligacionIdVep(e.target.value)}
               placeholder="Ej: 4"
               className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
             />
           </div>
           <div>
             <label className="block text-xs font-semibold text-slate-600 mb-1">Red / Canal de Pago</label>
             <select
               value={canalPagoVep}
               onChange={(e) => setCanalPagoVep(e.target.value)}
               className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm bg-white"
             >
               <option value="RED_LINK">Red Link (Homebanking)</option>
               <option value="PAGOMISCUENTAS_BANELCO">PagoMisCuentas / Banelco</option>
               <option value="RAPIPAGO">Rapipago (Presencial)</option>
               <option value="PAGOFACIL">Pago Fácil (Presencial)</option>
             </select>
           </div>
         </div>

         <button
           type="submit"
           className="w-full bg-emerald-700 hover:bg-emerald-600 text-white font-semibold py-2 rounded-lg text-sm transition cursor-pointer"
         >
           Emitir Volante de Pago
         </button>
       </form>

       {vepGenerado && (
         <div className="bg-emerald-50 border border-emerald-200 rounded-lg p-4 space-y-2">
           <div className="flex flex-wrap items-center justify-between gap-2">
             <span className="text-xs font-bold text-emerald-800 uppercase">
               VEP Activo · {vepGenerado.canalPago}
             </span>
             <span className="font-mono text-xs bg-white px-2 py-0.5 rounded border border-emerald-300">
               {vepGenerado.numeroVep}
             </span>
           </div>
           <p className="text-sm text-slate-700">
             Concepto: <strong>{vepGenerado.concepto}</strong>
           </p>
           <p className="text-lg font-bold text-emerald-950">
             Importe a Pagar: ${vepGenerado.importeTotal.toLocaleString('es-AR', { minimumFractionDigits: 2 })}
           </p>
           <button
             type="button"
             onClick={() => handleDescargarXml(vepGenerado.numeroVep)}
             className="w-full bg-slate-900 hover:bg-slate-800 text-white text-xs font-semibold py-2 rounded-lg transition cursor-pointer"
           >
             Descargar Mensaje Bancario (.XML)
           </button>
         </div>
       )}

       {xmlPreview && (
         <pre className="mt-3 bg-slate-900 text-emerald-300 p-3 rounded-lg text-xs overflow-x-auto max-h-40">
           {xmlPreview}
         </pre>
       )}
     </section>
        </div>

        {/* SECCIÓN 3: PANEL EXCLUSIVO DEL INSPECTOR */}
        {esInspector && (
          <div className="space-y-6 pt-2">
            <h2 className="text-base font-bold uppercase tracking-wider text-slate-500">
              Herramientas de Fiscalización y Recaudación (Rol Inspector)
            </h2>

            <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
              {/* Alta de Contribuyente */}
              <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6">
                <h3 className="text-base font-bold text-slate-800 mb-3">Alta de Contribuyente en Padrón</h3>
                <form onSubmit={handleCrearContribuyente} className="space-y-3">
                  <div className="grid grid-cols-2 gap-3">
                    <input
                      type="text"
                      required
                      placeholder="CUIT (11 dígitos)"
                      value={nuevoCuit}
                      onChange={(e) => setNuevoCuit(e.target.value)}
                      className="border border-slate-300 rounded-lg px-3 py-2 text-sm"
                    />
                    <input
                      type="number"
                      step="0.01"
                      required
                      placeholder="Alícuota IIBB %"
                      value={alicuota}
                      onChange={(e) => setAlicuota(e.target.value)}
                      className="border border-slate-300 rounded-lg px-3 py-2 text-sm"
                    />
                  </div>
                  <input
                    type="text"
                    required
                    placeholder="Razón Social"
                    value={razonSocial}
                    onChange={(e) => setRazonSocial(e.target.value)}
                    className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
                  />
                  <select
                    value={condicionIva}
                    onChange={(e) => setCondicionIva(e.target.value)}
                    className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm bg-white"
                  >
                    <option value="RESPONSABLE_INSCRIPTO">RESPONSABLE_INSCRIPTO</option>
                    <option value="MONOTRIBUTO">MONOTRIBUTO</option>
                    <option value="EXENTO">EXENTO</option>
                  </select>
                  <button
                    type="submit"
                    className="w-full bg-sky-900 hover:bg-sky-800 text-white font-semibold py-2 rounded-lg text-sm"
                  >
                    Dar de Alta Contribuyente
                  </button>
                </form>
              </section>

              {/* Stored Procedure Mora + Auditoría SQL */}
              <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6 space-y-5">
                <div>
                  <h3 className="text-base font-bold text-slate-800 mb-1">Motor de Mora (Stored Procedure)</h3>
                  <p className="text-xs text-slate-500 mb-3">
                    Ejecuta sp_actualizar_intereses_mora sobre obligaciones vencidas
                  </p>
                  <div className="flex gap-2">
                    <input
                      type="number"
                      step="0.01"
                      value={tasaMora}
                      onChange={(e) => setTasaMora(e.target.value)}
                      className="w-28 border border-slate-300 rounded-lg px-3 py-2 text-sm"
                    />
                    <button
                      type="button"
                      onClick={handleProcesarMora}
                      className="flex-1 bg-amber-600 hover:bg-amber-500 text-white font-semibold py-2 rounded-lg text-sm"
                    >
                      Recalcular Mora Masiva (%)
                    </button>
                  </div>
                </div>

                <div className="border-t border-slate-100 pt-4">
                  <h3 className="text-base font-bold text-slate-800 mb-2">Auditoría Automática (Trigger SQL)</h3>
                  <form onSubmit={handleConsultarAuditoria} className="flex gap-2 mb-3">
                    <input
                      type="number"
                      required
                      value={auditoriaId}
                      onChange={(e) => setAuditoriaId(e.target.value)}
                      placeholder="ID Obligación"
                      className="flex-1 border border-slate-300 rounded-lg px-3 py-1.5 text-sm"
                    />
                    <button
                      type="submit"
                      className="bg-slate-800 text-white text-sm px-4 py-1.5 rounded-lg hover:bg-slate-700"
                    >
                      Ver Historial
                    </button>
                  </form>

                  {auditorias.length > 0 && (
                    <div className="overflow-x-auto">
                      <table className="w-full text-xs text-left border-collapse">
                        <thead>
                          <tr className="bg-slate-100 text-slate-600">
                            <th className="p-2">Estado</th>
                            <th className="p-2">Interés</th>
                            <th className="p-2">Fecha UTC</th>
                          </tr>
                        </thead>
                        <tbody>
                          {auditorias.map((a) => (
                            <tr key={a.id} className="border-t border-slate-200">
                              <td className="p-2 font-medium">
                                {a.estadoAnterior} → <span className="text-sky-800">{a.estadoNuevo}</span>
                              </td>
                              <td className="p-2">
                                ${a.interesAnterior} → ${a.interesNuevo}
                              </td>
                              <td className="p-2 text-slate-500">
                                {new Date(a.fechaCambio).toLocaleString('es-AR')}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              </section>
            </div>

            {/* Conciliación Bancaria Batch */}
            <section className="bg-white rounded-xl shadow-sm border border-slate-200 p-6">
              <h3 className="text-base font-bold text-slate-800 mb-1">Conciliación Bancaria Batch (CSV / TXT)</h3>
              <p className="text-xs text-slate-500 mb-4">
                Procesamiento transaccional ACID con control de idempotencia por código de lote
              </p>

              <form onSubmit={handleConciliarLote} className="grid grid-cols-1 md:grid-cols-3 gap-3 items-end">
                <div>
                  <label className="block text-xs font-semibold text-slate-600 mb-1">Código de Lote Único</label>
                  <input
                    type="text"
                    required
                    value={codigoLote}
                    onChange={(e) => setCodigoLote(e.target.value)}
                    className="w-full border border-slate-300 rounded-lg px-3 py-2 text-sm"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-600 mb-1">Archivo de Rendición</label>
                  <input
                    type="file"
                    accept=".csv,.txt"
                    onChange={(e) => setArchivoLote(e.target.files?.[0] || null)}
                    className="w-full border border-slate-300 rounded-lg px-3 py-1.5 text-sm bg-slate-50"
                  />
                </div>
                <button
                  type="submit"
                  className="bg-emerald-700 hover:bg-emerald-600 text-white font-semibold py-2 px-4 rounded-lg text-sm"
                >
                  Procesar Rendición
                </button>
              </form>

              {resultadoLote && (
                <div className="mt-4 bg-slate-50 border border-slate-200 rounded-lg p-4 space-y-3">
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-center">
                    <div className="bg-white p-2 rounded border">
                      <p className="text-xs text-slate-500">Leídas</p>
                      <p className="font-bold">{resultadoLote.totalLineasLeidas}</p>
                    </div>
                    <div className="bg-white p-2 rounded border">
                      <p className="text-xs text-emerald-600">Imputadas</p>
                      <p className="font-bold text-emerald-700">{resultadoLote.pagosImputados}</p>
                    </div>
                    <div className="bg-white p-2 rounded border">
                      <p className="text-xs text-rose-600">Rechazadas</p>
                      <p className="font-bold text-rose-700">{resultadoLote.lineasRechazadas}</p>
                    </div>
                    <div className="bg-white p-2 rounded border">
                      <p className="text-xs text-sky-700">Total Recaudado</p>
                      <p className="font-bold text-sky-900">
                        ${resultadoLote.totalRecaudado.toLocaleString('es-AR', { minimumFractionDigits: 2 })}
                      </p>
                    </div>
                  </div>

                  {resultadoLote.detalleRechazos.length > 0 && (
                    <div className="text-xs space-y-1">
                      <p className="font-semibold text-rose-700">Detalle de líneas rechazadas:</p>
                      {resultadoLote.detalleRechazos.map((r, idx) => (
                        <div key={idx} className="bg-rose-50 text-rose-800 px-3 py-1.5 rounded border border-rose-200">
                          <strong>Línea {r.numeroLinea}:</strong> {r.motivoRechazo} ({r.contenidoCrudo})
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              )}
            </section>
          </div>
        )}
      </main>
    </div>
  );
}

export default App;