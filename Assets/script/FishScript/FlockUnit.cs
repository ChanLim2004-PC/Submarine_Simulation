using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FlockUnit : MonoBehaviour
{
    [Header("Model Axis Fix (모델 축이 90도/180도 돌아간 경우 입력)")]
    public Vector3 rotationOffset = Vector3.zero;

    [HideInInspector] public Vector3 moveDirection;
    [SerializeField] private float _FOVAngle;
    public float FOVAngle { get { return _FOVAngle; } }

    [SerializeField] private float _smoothDamp;
    public float smoothDamp { get { return _smoothDamp; } }

    private Vector3 _currentVelocity;
    public Vector3 currentVelocity { get; set; }

    private Flock assignedFlock;
    public float speed { get; set; }

    public Transform myTransform { get; set; }

    private void Awake()
    {
        myTransform = transform;
    }

    public void AssignFlock(Flock flock)
    {
        assignedFlock = flock;
    }

    public void InitializeSpeed(float speed)
    {
        this.speed = speed;
    }
}
