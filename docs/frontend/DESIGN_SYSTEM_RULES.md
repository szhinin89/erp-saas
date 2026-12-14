# Design System SSOT — Frontend ERP

Adaptador para desarrolladores y agentes. La arquitectura, componentes, layout e inline styles se
consultan en [frontend.md](../architecture/frontend.md); tipografía, apariencia base y procedimientos
de auditoría visual, en [DS_RULES.md](../design-system/DS_RULES.md).

## Objetivo

Orientar hacia las fuentes oficiales sin duplicar sus contratos.

## Fuentes oficiales

### 1. `frontend/src/styles/design-tokens.css`

Consultar [disciplina visual y tokens](../architecture/frontend.md#zh-visual-discipline-principio).

### 2. `frontend/src/styles/zh-ui.css`

Consultar [componentes oficiales](../architecture/frontend.md#design-system--estándares-únicos-obligatorios).

### 3. CSS local de módulo o página

Consultar [jerarquía CSS](../architecture/frontend.md#css--jerarquía-de-3-niveles) y
[consistencia visual global/local](../design-system/DS_RULES.md#1-qué-va-global-vs-qué-puede-quedar-local).

## CSS legacy

Consultar las restricciones de compatibilidad, la reutilización de utilidades globales vigentes
y las excepciones aprobadas en [frontend.md](../architecture/frontend.md#css--jerarquía-de-3-niveles).

## Orden global de carga

Consultar el punto de entrada global y la composición de las capas en
[frontend.md](../architecture/frontend.md#css--jerarquía-de-3-niveles).
