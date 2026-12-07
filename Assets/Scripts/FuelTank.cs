/* 
    BEGIN TYPEDEF STRUCT fueltank 
        Capacity : REAL
        posX     : REAL
        posY     : REAL
        Mass     : REAL
    END TYPEDEF fueltank
*/

using UnityEngine;

public class FuelTank : MonoBehaviour {
    
    public float Capacity; // kg
    public float Mass;     // kg
    public float Level => Mass / Capacity;
    public float density;

}