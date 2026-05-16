import { useEffect, useRef, useState } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(
  groupId: string,
  onEvent: (event: string, data?: unknown) => void
): { connected: boolean; invoke: (method: string, ...args: unknown[]) => Promise<void> } {
  const onEventRef = useRef(onEvent)
  useEffect(() => { onEventRef.current = onEvent })
  const connRef = useRef<signalR.HubConnection | null>(null)
  const invokeRef = useRef<(method: string, ...args: unknown[]) => Promise<void>>(
    async () => {}
  )
  const [connected, setConnected] = useState(false)

  useEffect(() => {
    let active = true
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    connRef.current = conn

    conn.on('PartnerStatusChanged', d => onEventRef.current('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEventRef.current('SynthesisStarted'))
    conn.on('ReportsReady', () => onEventRef.current('ReportsReady'))
    conn.on('SynthesisFailed', () => onEventRef.current('SynthesisFailed'))
    conn.on('JointSessionReady', () => onEventRef.current('JointSessionReady'))
    conn.on('JointMessage', d => onEventRef.current('JointMessage', d))
    conn.on('ParticipantDisconnected', () => onEventRef.current('ParticipantDisconnected'))
    conn.on('ParticipantReconnected', () => onEventRef.current('ParticipantReconnected'))
    conn.on('AgreementReached', d => onEventRef.current('AgreementReached', d))

    conn.start()
      .then(() => {
        if (active) {
          setConnected(true)
          return conn.invoke('JoinSession', groupId)
        }
      })
      .catch(err => {
        console.error('SignalR connection failed:', err)
        onEventRef.current('ConnectionFailed')
      })

    invokeRef.current = async (method: string, ...args: unknown[]) => {
      const c = connRef.current
      if (c?.state === signalR.HubConnectionState.Connected) {
        await c.invoke(method, ...args)
      }
    }

    return () => {
      active = false
      connRef.current = null
      setConnected(false)
      conn.stop()
    }
  }, [groupId])

  return {
    connected,
    invoke: async (method: string, ...args: unknown[]) => invokeRef.current(method, ...args)
  }
}
