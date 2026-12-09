const API_URL = 'http://localhost:5020/api';

export interface LoginResponse {
  token: string;
  cuit: string;
  rol: 'CONTRIBUYENTE' | 'INSPECTOR';
  expiraEnMinutos: number;
}

export interface EstadoCuenta {
  contribuyenteId: number;
  cuit: string;
  razonSocial: string;
  obligacionesPendientes: number;
  capitalAdeudado: number;
  interesesAdeudados: number;
  deudaTotal: number;
}

export interface Obligacion {
  id: number;
  contribuyenteId: number;
  tipoImpuesto: string;
  periodo: string;
  fechaVencimiento: string;
  capitalOriginal: number;
  interesAcumulado: number;
  estado: string;
}

export interface VolantePago {
  id: number;
  numeroVep: string;
  obligacionId: number;
  cuitContribuyente: string;
  concepto: string;
  canalPago: string;
  importeTotal: number;
  fechaGeneracion: string;
  fechaExpiracion: string;
  estado: string;
}

export interface ResultadoConciliacion {
  codigoLote: string;
  totalLineasLeidas: number;
  pagosImputados: number;
  lineasRechazadas: number;
  totalRecaudado: number;
  detalleRechazos: {
    numeroLinea: number;
    contenidoCrudo: string;
    motivoRechazo: string;
  }[];
}

export interface AuditoriaItem {
  id: number;
  obligacionId: number;
  estadoAnterior: string;
  estadoNuevo: string;
  interesAnterior: number;
  interesNuevo: number;
  fechaCambio: string;
}

async function request<T>(endpoint: string, options: RequestInit = {}): Promise<T> {
  const token = localStorage.getItem('tributocore_token');
  const headers = new Headers(options.headers);

  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  if (!(options.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const response = await fetch(`${API_URL}${endpoint}`, {
    ...options,
    headers,
  });

  if (!response.ok) {
    if (response.status === 401) throw new Error('Sesión expirada o credenciales inválidas (401).');
    if (response.status === 403) throw new Error('No tenés permisos para realizar esta operación (403).');

    const errorData = await response.json().catch(() => null);
    throw new Error(errorData?.error || `Error HTTP ${response.status}`);
  }

  const contentType = response.headers.get('content-type') || '';
  if (contentType.includes('application/xml') || contentType.includes('text/xml')) {
    return (await response.text()) as unknown as T;
  }

  return response.json();
}

export const api = {
  registrarClaveFiscal: (cuit: string, claveFiscal: string, rol: string) =>
    request<{ mensaje: string }>('/Auth/registrar', {
      method: 'POST',
      body: JSON.stringify({ cuit, claveFiscal, rol }),
    }),

  login: (cuit: string, claveFiscal: string) =>
    request<LoginResponse>('/Auth/login', {
      method: 'POST',
      body: JSON.stringify({ cuit, claveFiscal }),
    }),

  obtenerEstadoCuenta: (cuit: string) =>
    request<EstadoCuenta>(`/Tributos/estado-cuenta/${cuit}`),

  crearContribuyente: (data: {
    cuit: string;
    razonSocial: string;
    condicionIva: string;
    alicuotaIIBB: number;
  }) =>
    request('/Tributos/contribuyentes', {
      method: 'POST',
      body: JSON.stringify(data),
    }),

  liquidarIIBB: (data: {
    cuit: string;
    periodo: string;
    baseImponible: number;
    fechaVencimiento: string;
  }) =>
    request<Obligacion>('/Tributos/liquidar-iibb', {
      method: 'POST',
      body: JSON.stringify(data),
    }),

  procesarMora: (tasaDiaria: number) =>
    request<{ mensaje: string }>(`/Tributos/procesar-mora?tasaDiaria=${tasaDiaria}`, {
      method: 'POST',
    }),

  generarVep: (obligacionId: number, canalPago: string) =>
    request<VolantePago>(
      `/Tributos/generar-vep/${obligacionId}?canalPago=${encodeURIComponent(canalPago)}`,
      {
        method: 'POST',
      }
    ),

  descargarVepXml: (numeroVep: string) =>
    request<string>(`/Tributos/vep/${numeroVep}/xml`),

  conciliarLote: (codigoLote: string, archivo: File) => {
    const formData = new FormData();
    formData.append('archivo', archivo);
    return request<ResultadoConciliacion>(
      `/Tributos/conciliar-lote?codigoLote=${encodeURIComponent(codigoLote)}`,
      {
        method: 'POST',
        body: formData,
      }
    );
  },

  obtenerAuditoria: (obligacionId: number) =>
    request<AuditoriaItem[]>(`/Tributos/auditoria/${obligacionId}`),
};