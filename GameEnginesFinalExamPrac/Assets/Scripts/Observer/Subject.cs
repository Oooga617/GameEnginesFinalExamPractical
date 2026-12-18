using UnityEngine;
using System.Collections;
using System;

public abstract class Subject : MonoBehaviour
{

    ArrayList observers = new ArrayList();


    protected void Attach(Observer observer)
    {
        observers.Add(observer);
    }

    protected void Detach (Observer observer)
    {
        observers.Remove(observer);
    }

    protected void NotifyObservers()
    {
        foreach (Observer observer in observers)
        {
            observer.Notify(this);
        }
    }
}
