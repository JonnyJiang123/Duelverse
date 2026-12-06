local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_DESTROY);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_ATTACK_ANNOUNCE);e:SetCondition(function(e,tp)return Duel.GetAttacker():IsControler(1-tp) end);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
 local a=Duel.GetAttacker();if chk==0 then return a~=nil end
 Duel.SetOperationInfo(0,CATEGORY_DESTROY,a,1,0,0)
end
function s.operation(e,tp)
 local a=Duel.GetAttacker();if Duel.NegateAttack() and a and a:IsRelateToBattle() then Duel.Destroy(a,REASON_EFFECT) end
end
